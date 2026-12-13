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

public class VersionPresetTests
{
    private static Models.BuildInfo B(string title, string build) => new("id", title, build, "amd64", null);

    [Fact]
    public void Experimental_findet_26340_aber_nicht_26300()
    {
        var p = VersionCatalog.All.First(v => v.Name == "Windows 11 26H2 Experimental");
        Assert.True(p.Matches(B("Windows 11 Insider Preview Feature Update (26340.10147)", "26340.10147")));
        Assert.False(p.Matches(B("Windows 11, version 26H2 (26300.10253)", "26300.10253")));
    }

    [Fact]
    public void Server_und_Client_mit_gleicher_Buildnummer_werden_getrennt()
    {
        var client = VersionCatalog.All.First(v => v.Name == "Windows 11 24H2");
        var server = VersionCatalog.All.First(v => v.Name.StartsWith("Windows Server 2025"));
        var srvBuild = B("Windows Server 2025 (26100.4000)", "26100.4000");
        Assert.False(client.Matches(srvBuild));
        Assert.True(server.Matches(srvBuild));
    }
}

public class ConverterPhaseTests
{
    [Theory]
    [InlineData("\u001b[100;97m=== Adding Microsoft Edge . . .\u001b[0m", "Microsoft Edge integrieren")]
    [InlineData("[100;97m=== Adding Apps . . .[0m", "Store-Apps integrieren")]
    [InlineData("=== Creating winre.wim . . .", "WinRE (winre.wim) erstellen")]
    [InlineData("=== Creating boot.wim . . .", "boot.wim erstellen")]
    [InlineData("=== Adding winre.wim to install.wim . . .", "WinRE in install.wim einfügen")]
    [InlineData("=== Updating install.wim / 2 image{s} . . .", "install.wim aktualisieren (2 Images)")]
    [InlineData("=== Converting install.wim to install.esd . . .", "install.wim → install.esd (ESD-Kompression)")]
    [InlineData("=== Creating Edition: Pro N", "Edition erzeugen: Pro N")]
    [InlineData("Mounting image", "Image einbinden (Mount)")]
    [InlineData("Unmounting image", "Image aushängen (Unmount)")]
    public void Phasen_werden_erkannt_und_uebersetzt(string line, string expected) =>
        Assert.Equal(expected, ConverterPhaseTracker.PhaseTitle(ConverterPhaseTracker.StripAnsi(line)));

    [Theory]
    [InlineData("=== Running UUP Converter v128m ===")]
    [InlineData("=== Configured Options . . .")]
    [InlineData("==== ERROR ====")]
    [InlineData("Microsoft.WindowsStore_8wekyb3d8bbwe")]
    [InlineData("[=========================81.0%=============            ]")]
    public void Keine_Phase(string line) => Assert.Null(ConverterPhaseTracker.PhaseTitle(line));

    [Theory]
    [InlineData("[=========================81.0%=============            ]", true)]
    [InlineData("[                           0.0%                           ]", true)]
    [InlineData("[==========================100.0%==========================]", true)]
    [InlineData("Archiving file data: 1200 MiB of 6000 MiB (20%) done", true)]
    [InlineData("The operation completed successfully.", false)]
    [InlineData("=== Adding Apps . . .", false)]
    [InlineData("Image Version: 10.0.26100.6", false)]
    [InlineData("37% complete", true)]
    [InlineData("Scanning source tree (500 files in 44 directories) 0% complete", true)]
    [InlineData("Scanning source tree complete (981 files in 92 directories)", false)]
    [InlineData("Storage optimization saved 35 files, 1026048 bytes (0% of image)", false)]
    public void Fortschrittszeilen(string line, bool expected) => Assert.Equal(expected, ConverterPhaseTracker.IsProgressLine(line));

    [Theory]
    [InlineData("Paint_11.2601.440.0_language-de.msix", true)]
    [InlineData("GameBar_7.325.7221.0_scale-150.appx", true)]
    [InlineData("AppInstaller_language-af.msix", true)]
    [InlineData("Paint_11.2601.440.0_x64.msix", false)]
    [InlineData("Microsoft-Windows-LanguageFeatures-Basic-de-de-Package-amd64.cab", false)]
    [InlineData("professional_de-de.esd", false)]
    public void Sprach_und_Skalierungspakete(string name, bool expected) =>
        Assert.Equal(expected, UUDumpBuilder.Core.Downloads.Aria2Downloader.IsResourcePackage(name));

    [Fact]
    public void Geplante_Phasen_stehen_von_Anfang_an_als_ausstehend_da()
    {
        var plan = ConverterPhaseTracker.Plan(new ConvertOptions { VirtualEditions = ["Enterprise", "Education"] });
        var snap = new ConverterPhaseTracker(plan).Snapshot(DateTimeOffset.Now);

        Assert.True(snap.Count >= 10);
        Assert.All(snap, s => Assert.Equal(StepState.Pending, s.State));
        Assert.Equal("UUP-Informationen prüfen", snap[0].Title);
        Assert.Equal("ISO erstellen", snap[^1].Title);
        Assert.Contains(snap, s => s.Title == "WinRE (winre.wim) erstellen");
        Assert.Contains(snap, s => s.Title == "Zusätzliche Editionen erzeugen (2)");
    }

    [Fact]
    public void Optionen_bestimmen_den_Plan()
    {
        var titles = ConverterPhaseTracker.Plan(new ConvertOptions { SkipWinRE = true, SkipEdge = true, Wim2Esd = false, SkipIso = true })
            .Select(p => p.Title).ToList();
        Assert.DoesNotContain("WinRE (winre.wim) erstellen", titles);
        Assert.DoesNotContain("Microsoft Edge integrieren", titles);
        Assert.DoesNotContain("ISO erstellen", titles);
        Assert.DoesNotContain(titles, t => t.Contains("install.esd"));
        Assert.Contains("install.wim neu aufbauen", titles);
    }

    [Fact]
    public void Plan_folgt_dem_echten_Ablauf_bei_aktuellen_Builds()
    {
        // Wie im Sandbox-Build 29716.1013: Bereinigung ohne eigene Überschrift, ESD ohne Neuaufbau von install.wim.
        var titles = ConverterPhaseTracker.Plan(new ConvertOptions(), 29716).Select(p => p.Title).ToList();
        Assert.DoesNotContain("DISM-Bereinigung", titles);
        Assert.DoesNotContain("install.wim neu aufbauen", titles);
        Assert.Contains("Updates integrieren (inkl. DISM-Bereinigung)", titles);

        var old = ConverterPhaseTracker.Plan(new ConvertOptions(), 25398).Select(p => p.Title).ToList();
        Assert.Contains("DISM-Bereinigung", old);
        Assert.Contains("Updates integrieren", old);
    }

    [Fact]
    public void Updates_Phase_mit_Bereinigung_erkennt_die_Converter_Ueberschrift()
    {
        var t = new ConverterPhaseTracker(ConverterPhaseTracker.Plan(new ConvertOptions(), 29716));
        var now = DateTimeOffset.Now;
        t.Feed("=== Adding Updates . . .", now);
        Assert.Contains(t.Snapshot(now), s => s.Title == "Updates integrieren (inkl. DISM-Bereinigung)" && s.State == StepState.Running);
    }

    [Theory]
    [InlineData("29716.1013", 29716)]
    [InlineData("26100.1", 26100)]
    [InlineData(null, null)]
    [InlineData("abc", null)]
    public void Build_Hauptnummer(string? build, int? expected) => Assert.Equal(expected, ConverterStep.MajorBuild(build));

    [Fact]
    public void Phasen_werden_gruen_unerwartete_eingefuegt_fehlende_uebersprungen()
    {
        var t = new ConverterPhaseTracker([new("UUP-Informationen prüfen"), new("install.wim erstellen"), new("Microsoft Edge integrieren"), new("ISO erstellen")]);
        var now = DateTimeOffset.Now;

        t.Feed("=== Checking UUP Info . . .", now);
        t.Feed("=== Creating install.wim . . .", now.AddSeconds(2));
        t.Feed("Applying image", now.AddSeconds(3)); // nicht geplant → nach „install.wim erstellen“ einfügen
        t.Feed("[==========================100.0%==========================]", now.AddSeconds(4));
        var snap = t.Snapshot(now.AddSeconds(4));
        Assert.Equal(["UUP-Informationen prüfen", "install.wim erstellen", "Image anwenden", "Microsoft Edge integrieren", "ISO erstellen"], snap.Select(s => s.Title));
        Assert.Equal([StepState.Completed, StepState.Completed, StepState.Running, StepState.Pending, StepState.Pending], snap.Select(s => s.State));
        Assert.Equal(TimeSpan.FromSeconds(2), snap[0].Duration);
        Assert.True(t.Fraction < 0.75, $"Ein DISM-Balken bei 100 % darf nicht die ganze Konvertierung füllen ({t.Fraction:P0}).");

        t.Feed("=== Creating ISO . . .", now.AddSeconds(6)); // Edge kam nicht
        t.Finish(now.AddSeconds(8), success: true);
        snap = t.Snapshot(now.AddSeconds(8));
        Assert.Equal(StepState.Skipped, snap[3].State);
        Assert.Equal(StepState.Completed, snap[4].State);
        Assert.Equal(1, t.Fraction);
    }

    [Fact]
    public void Gleichartige_Meldungen_bleiben_eine_Phase()
    {
        var t = new ConverterPhaseTracker([new("Zusätzliche Editionen erzeugen (2)", "Edition erzeugen")]);
        var now = DateTimeOffset.Now;
        t.Feed("=== Creating Edition: Enterprise", now);
        Assert.False(t.Feed("=== Creating Edition: Education", now.AddSeconds(1)));
        Assert.Single(t.Snapshot(now));
        Assert.Equal("Zusätzliche Editionen erzeugen (2)", t.Current);
    }
}

public class DismSelectionTests
{
    private const string Snippet =
        "set \"DandIRoot=%KitsRoot%Assessment and Deployment Kit\\Deployment Tools\"\r\n" +
        "if exist \"%DandIRoot%\\%xOS%\\DISM\\dism.exe\" (\r\n" +
        "set _ADK=1\r\n" +
        ")\r\n";

    [Fact]
    public void Patch_ergaenzt_Abfrage_einmalig()
    {
        var once = DismSelection.Patch(Snippet);
        Assert.NotNull(once);
        Assert.Contains("if not defined UUDB_SYSTEM_DISM if exist \"%DandIRoot%\\%xOS%\\DISM\\dism.exe\" (\r\n", once);
        Assert.Same(once, DismSelection.Patch(once!)); // zweiter Aufruf ändert nichts
        Assert.Equal(Snippet.Length + "if not defined UUDB_SYSTEM_DISM ".Length, once!.Length);
    }

    [Fact]
    public void Patch_aendert_nichts_wenn_Stelle_fehlt_oder_mehrdeutig() =>
        Assert.Multiple(
            () => Assert.Null(DismSelection.Patch("echo nichts")),
            () => Assert.Null(DismSelection.Patch(Snippet + Snippet)));

    [Fact]
    public void Option_ist_standardmaessig_an_und_nicht_in_der_ini()
    {
        Assert.True(new ConvertOptions().UseSystemDism);
        Assert.DoesNotContain("UseSystemDism", ConvertConfigWriter.BuildIni(new ConvertOptions()));
    }
}

public class ExperimentalPickTests
{
    private static Models.BuildInfo B(string build, int day) =>
        new("id" + build, $"Windows 11 Insider Preview Feature Update ({build})", build, "amd64", new DateTimeOffset(2026, 12, day, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Hoechste_Nummer_unter_aktuellen_Builds_alte_Zweige_ignoriert()
    {
        var builds = new[]
        {
            B("26340.10147", 4),   // Experimental
            B("26320.10137", 5),   // Beta, einen Tag später
            new Models.BuildInfo("old", "Windows 11 Insider Preview (28120.3722)", "28120.3722", "amd64", new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)),
        };

        Assert.Equal("26340.10147", UupDumpClient.PickExperimental(builds).First().Build);
    }
}

public class SupplementalPackageTests
{
    [Theory]
    [InlineData("Critical OOBE Update for Windows 11 - KB5135000 (26100.10073)", true)]
    [InlineData("Windows 11, version 24H2 (26100.10251)", false)]
    [InlineData("Windows 11, version 25H2 (26200.9550)", false)]
    [InlineData(".NET Framework Security Update for Windows 11 - KB5137282 (26200.9366)", true)]
    [InlineData("Update for Windows Feature Experience Pack for Windows 10 Version 20H2 (19041.671)", true)]
    [InlineData("Windows 11 Insider Preview Feature Update (26340.10147)", false)]
    [InlineData("Feature update for Windows Insider Preview 10.0.26320.10003 (ge_release_flt_upr) (26320.10003)", false)]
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

public class SandboxTests
{
    private sealed class NullSink : ILogSink
    {
        public void Write(LogEntry entry) { }
    }

    [Fact]
    public void Wsb_bindet_App_Ausgabe_und_dotnet_ein_und_startet_die_App()
    {
        var xml = Sandbox.WindowsSandbox.CreateConfiguration(new Sandbox.SandboxSettings
        {
            AppDirectory = @"C:\Tools\UUDumpBuilder\bin\",
            OutputDirectory = @"C:\UUDumpBuilder\29716_amd64_de-de",
            DotnetRoot = @"C:\Program Files\dotnet",
        }, "UUDumpBuilder.exe");
        var doc = System.Xml.Linq.XDocument.Parse(xml);
        var root = doc.Root!;

        Assert.Equal("25000", root.Element("MemoryInMB")!.Value);
        Assert.Equal("Disable", root.Element("vGPU")!.Value);
        Assert.Equal("Default", root.Element("Networking")!.Value);
        var maps = root.Element("MappedFolders")!.Elements("MappedFolder")
            .Select(m => (Host: m.Element("HostFolder")!.Value, Box: m.Element("SandboxFolder")!.Value, Ro: m.Element("ReadOnly")!.Value))
            .ToList();
        Assert.Contains((@"C:\Tools\UUDumpBuilder\bin", @"C:\UUDumpBuilder\App", "true"), maps);
        Assert.Contains((@"C:\UUDumpBuilder\29716_amd64_de-de", @"C:\UUDumpBuilder\Ausgabe", "false"), maps);
        Assert.Contains((@"C:\Program Files\dotnet", @"C:\Program Files\dotnet", "true"), maps);
        Assert.Equal("\"C:\\UUDumpBuilder\\App\\UUDumpBuilder.exe\" --sandbox-state \"C:\\UUDumpBuilder\\Ausgabe\\sandbox-state.json\"",
            root.Element("LogonCommand")!.Element("Command")!.Value);
    }

    [Fact]
    public void Ohne_dotnet_Pfad_keine_dotnet_Einbindung()
    {
        var xml = Sandbox.WindowsSandbox.CreateConfiguration(new Sandbox.SandboxSettings
        {
            AppDirectory = @"C:\App", OutputDirectory = @"C:\Out", MemoryMb = 16000,
        }, "UUDumpBuilder.exe");
        Assert.DoesNotContain("dotnet", xml);
        Assert.Contains("<MemoryInMB>16000</MemoryInMB>", xml);
    }

    [Theory]
    [InlineData(@"C:\UUDumpBuilder\29716.1013_amd64_de-de", @"C:\UUDumpBuilder")]
    [InlineData(@"D:\Builds", @"D:\Builds")]
    [InlineData(@"C:\UUDumpBuilder", @"C:\UUDumpBuilder")]
    public void Ausnahme_gilt_fuer_den_obersten_Ordner(string work, string expected) =>
        Assert.Equal(expected, Sandbox.DefenderStatus.SuggestedExclusion(work));

    [Fact]
    public void Defender_Pruefung_der_Ausnahmen()
    {
        var work = @"C:\UUDumpBuilder\29716_amd64_de-de";
        Assert.False(new Sandbox.DefenderInfo(false, null).Scans(work));
        Assert.Null(new Sandbox.DefenderInfo(true, null).Scans(work));
        Assert.True(new Sandbox.DefenderInfo(true, [@"D:\Other"]).Scans(work));
        Assert.False(new Sandbox.DefenderInfo(true, [@"C:\UUDumpBuilder\"]).Scans(work));
        Assert.True(new Sandbox.DefenderInfo(true, [@"C:\UUDump"]).Scans(work));
        Assert.Equal("Add-MpPreference -ExclusionPath \"C:\\UUDumpBuilder\"", Sandbox.DefenderStatus.ExclusionCommand(@"C:\UUDumpBuilder"));
    }

    [Fact]
    public async Task ISO_wird_in_den_Ausgabeordner_kopiert()
    {
        var work = Directory.CreateTempSubdirectory("uudb-work").FullName;
        var output = Path.Combine(Path.GetTempPath(), "uudb-out-" + Guid.NewGuid().ToString("N"));
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(work, "TEST.ISO"), new byte[3_000_000]);
            var progress = new List<StepProgress>();
            await new CopyIsoStep(output, @"C:\Host\Out").RunAsync(
                new BuildContext(work, new NullSink()), new Progress<StepProgress>(progress.Add), CancellationToken.None);

            Assert.Equal(3_000_000, new FileInfo(Path.Combine(output, "TEST.ISO")).Length);
            Assert.False(File.Exists(Path.Combine(output, "TEST.ISO.part")));
        }
        finally
        {
            Directory.Delete(work, true);
            if (Directory.Exists(output)) Directory.Delete(output, true);
        }
    }

    [Fact]
    public async Task Ohne_ISO_schlaegt_das_Kopieren_fehl()
    {
        var work = Directory.CreateTempSubdirectory("uudb-work").FullName;
        try
        {
            await Assert.ThrowsAsync<FileNotFoundException>(() => new CopyIsoStep(Path.Combine(work, "out")).RunAsync(
                new BuildContext(work, new NullSink()), new Progress<StepProgress>(), CancellationToken.None));
        }
        finally
        {
            Directory.Delete(work, true);
        }
    }

    [Fact]
    public void Plan_haengt_Kopierschritt_nur_mit_Ausgabeordner_an()
    {
        var build = new Models.BuildInfo("uuid", "Windows 11", "29716.1013", "amd64", null);
        var api = new UupDumpClient();
        var basis = new BuildRequest(build, "de-de", ["professional"], new ConvertOptions(), @"C:\W", false);

        Assert.DoesNotContain(BuildPlan.Create(basis, api), s => s is CopyIsoStep);
        Assert.Contains(BuildPlan.Create(basis with { OutputDirectory = @"C:\Out" }, api), s => s is CopyIsoStep);
        Assert.DoesNotContain(BuildPlan.Create(basis with { OutputDirectory = @"C:\Out", DownloadOnly = true }, api), s => s is CopyIsoStep);
    }
}
public class WorkDirectoryTests
{
    [Theory]
    // Standard: Basisordner + Build-Unterordner
    [InlineData(@"C:\UUDumpBuilder", null, @"C:\UUDumpBuilder\29716.1013_amd64_de-de")]
    // Selbst gewählter Ordner bleibt, der Build-Unterordner wird angehängt
    [InlineData(@"N:\MPC\Build", "29716.1001_amd64_de-de", @"N:\MPC\Build\29716.1013_amd64_de-de")]
    [InlineData(@"N:\MPC\Build\", null, @"N:\MPC\Build\29716.1013_amd64_de-de")]
    // Zuletzt angehängter Unterordner wird ersetzt, nicht verschachtelt
    [InlineData(@"N:\MPC\Build\29716.1001_amd64_de-de", "29716.1001_amd64_de-de", @"N:\MPC\Build\29716.1013_amd64_de-de")]
    [InlineData(@"C:\UUDumpBuilder\29716.1001_amd64_de-de", "29716.1001_amd64_de-de", @"C:\UUDumpBuilder\29716.1013_amd64_de-de")]
    // Laufwerkswurzel und leere Eingabe
    [InlineData(@"N:\", null, @"N:\29716.1013_amd64_de-de")]
    [InlineData("", null, @"C:\UUDumpBuilder\29716.1013_amd64_de-de")]
    public void Basisordner_bleibt_erhalten(string current, string? previous, string expected) =>
        Assert.Equal(expected, BuildPlan.SuggestWorkDirectory(current, previous, "29716.1013_amd64_de-de"));

    [Fact]
    public void Unterordner_ohne_Leerzeichen() =>
        Assert.Equal("26100.1_amd_64_xx-xx", BuildPlan.WorkFolderName("26100.1", "amd 64", null));
}
