using System.Text.Json;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Editions;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Pipeline;

namespace UUDumpBuilder.Core.Tests;

public class ConvertConfigWriterTests
{
    [Fact]
    public void Ini_enthaelt_ESD_und_virtuelle_Editionen()
    {
        var o = new ConvertOptions { VirtualEditions = ["Enterprise", "Education"] };
        var ini = ConvertConfigWriter.BuildIni(o);

        Assert.Contains("wim2esd      =1", ini);
        Assert.Contains("vwim2esd     =1", ini);
        Assert.Contains("vAutoEditions=Enterprise,Education", ini);
        Assert.Contains("[Store_Apps]", ini);
    }

    [Fact]
    public void Ini_spiegelt_abgewaehlte_Optionen()
    {
        var o = new ConvertOptions { AddUpdates = false, SkipEdge = true, NetFx3 = true };
        var ini = ConvertConfigWriter.BuildIni(o);

        Assert.Contains("AddUpdates   =0", ini);
        Assert.Contains("SkipEdge     =1", ini);
        Assert.Contains("NetFx3       =1", ini);
    }
}

public class VirtualEditionsTests
{
    [Fact]
    public void Enterprise_und_EnterpriseN_brauchen_Pro_und_ProN()
    {
        var bases = VirtualEditions.RequiredBases(["Enterprise", "EnterpriseN"]);
        Assert.Equal(new HashSet<string> { "PROFESSIONAL", "PROFESSIONALN" }, bases);
    }
}

public class ApiParsingTests
{
    [Fact]
    public void Builds_als_Objekt_oder_Array()
    {
        const string json = """{"0":{"title":"Windows 11","build":"26300.10253","arch":"amd64","created":1765500000,"uuid":"a6bc"}}""";
        using var doc = JsonDocument.Parse(json);
        var builds = UupDumpClient.ParseBuilds(doc.RootElement);

        var b = Assert.Single(builds);
        Assert.Equal("a6bc", b.Uuid);
        Assert.Equal("26300.10253", b.Build);
        Assert.NotNull(b.Created);
    }
}

public class RateLimitTests
{
    [Fact]
    public void Rate_Limit_wird_an_Status_und_Text_erkannt()
    {
        Assert.True(UupDumpClient.IsRateLimit(new UupDumpApiException("get.php: USER_RATE_LIMITED", System.Net.HttpStatusCode.OK)));
        Assert.True(UupDumpClient.IsRateLimit(new UupDumpApiException("x", System.Net.HttpStatusCode.TooManyRequests)));
        Assert.False(UupDumpClient.IsRateLimit(new UupDumpApiException("get.php: UNSUPPORTED_LANG", System.Net.HttpStatusCode.BadRequest)));
    }
}

public class SupplementalPackageTests
{
    [Theory]
    [InlineData("Critical OOBE Update for Windows 11 - KB5135000 (26100.10073)", true)]
    [InlineData("Windows 11, version 24H2 (26100.10251)", false)]
    [InlineData("Windows 11, version 25H2 (26200.9550)", false)]
    public void OOBE_und_KB_werden_erkannt(string title, bool expected) =>
        Assert.Equal(expected, UupDumpClient.IsSupplementalPackage(title));
}

public class PipelineTests
{
    private sealed class ListSink : ILogSink
    {
        public List<LogEntry> Entries { get; } = [];
        public void Write(LogEntry entry) => Entries.Add(entry);
    }

    private sealed class FailingStep : IBuildStep
    {
        public string Id => "fail";
        public string Title => "Fehlschlag";
        public double Weight => 1;
        public Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct) =>
            throw new InvalidOperationException("kaputt");
    }

    [Fact]
    public async Task Fehler_stoppt_Pipeline_und_landet_im_Log()
    {
        var sink = new ListSink();
        var states = new List<(string, StepState)>();
        var pipeline = new BuildPipeline([new FailingStep()]);
        pipeline.StepStateChanged += (_, e) => states.Add((e.Step.Id, e.State));

        var ok = await pipeline.RunAsync(new BuildContext(Path.GetTempPath(), sink), CancellationToken.None);

        Assert.False(ok);
        Assert.Contains(("fail", StepState.Failed), states);
        Assert.Contains(sink.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("kaputt"));
    }
}
