using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Downloads;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Pipeline;
using Xunit.Abstractions;

namespace UUDumpBuilder.Core.Tests;

/// <summary>
/// Tests gegen das echte UUP dump und echtes aria2. Laufen nur mit UUDB_ONLINE=1,
/// weil sie Netzwerk brauchen und die API ein Rate-Limit hat.
/// </summary>
public class OnlineTests(ITestOutputHelper output)
{
    private sealed class OutputSink(ITestOutputHelper output) : ILogSink
    {
        public List<LogEntry> Entries { get; } = [];

        public void Write(LogEntry entry)
        {
            lock (Entries)
            {
                Entries.Add(entry);
            }

            output.WriteLine($"{entry.Time:HH:mm:ss} [{entry.Level}] {entry.Source}: {entry.Message}");
        }
    }

    private sealed class SyncProgress(List<StepProgress> list) : IProgress<StepProgress>
    {
        public void Report(StepProgress value)
        {
            lock (list)
            {
                list.Add(value);
            }
        }
    }

    [SkippableFact]
    public async Task Experimental_Kanal_liefert_26H2_Insider_Build()
    {
        Skip.IfNot(Environment.GetEnvironmentVariable("UUDB_ONLINE") == "1", "Online-Test: UUDB_ONLINE=1 setzen.");

        var builds = await new UupDumpClient().FetchLatestAsync(ReleaseChannel.Dev, Architecture.Amd64);
        var first = Assert.IsType<BuildInfo>(builds.FirstOrDefault(), exactMatch: false);
        output.WriteLine($"Experimental: {first.Title} ({first.Build})");
        var major = int.Parse(first.Build.Split('.')[0]);
        Assert.InRange(major, 26300, 27999);
        Assert.Equal("amd64", first.Arch);
    }

    [SkippableFact]
    public async Task Kleinste_Dateien_eines_echten_Builds_mit_aria2_laden()
    {
        Skip.IfNot(Environment.GetEnvironmentVariable("UUDB_ONLINE") == "1", "Online-Test: UUDB_ONLINE=1 setzen.");

        var api = new UupDumpClient();
        var build = (await api.FetchLatestAsync(ReleaseChannel.Retail, Architecture.Amd64))[0];
        var set = await api.GetFilesAsync(build.Uuid, "de-de", ["PROFESSIONAL"]);
        var smallest = set.Files.Where(f => f.Size > 0).OrderBy(f => f.Size).Take(3).ToList();
        output.WriteLine($"{build.Title}: {set.Files.Count} Dateien, teste {string.Join(", ", smallest.Select(f => $"{f.Name} ({f.Size} B)"))}");

        var sink = new OutputSink(output);
        var dir = Path.Combine(Path.GetTempPath(), "UUDumpBuilder-OnlineTest");
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }

        var aria2 = await new ToolProvisioner().EnsureAsync(ToolProvisioner.Aria2, sink, "download", CancellationToken.None);
        var reports = new List<StepProgress>();
        await new Aria2Downloader(aria2).DownloadAsync(smallest, dir, sink, "download", new SyncProgress(reports), CancellationToken.None);

        foreach (var f in smallest)
        {
            var path = Path.Combine(dir, f.Name);
            Assert.True(File.Exists(path), $"{f.Name} fehlt");
            Assert.Equal(f.Size, new FileInfo(path).Length);
            var sha1 = Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(File.ReadAllBytes(path)));
            Assert.Equal(f.Sha1.ToLowerInvariant(), sha1);
        }

        Assert.Contains(reports, r => r.Fraction == 1);
        Assert.DoesNotContain(sink.Entries, e => e.Level == LogLevel.Error);

        // Zweiter Lauf: Dateien sind schon da, aria2 prüft nur und lädt nichts neu (Cache).
        var before = smallest.Select(f => File.GetLastWriteTimeUtc(Path.Combine(dir, f.Name))).ToList();
        await new Aria2Downloader(aria2).DownloadAsync(smallest, dir, sink, "download", new SyncProgress([]), CancellationToken.None);
        Assert.Equal(before, smallest.Select(f => File.GetLastWriteTimeUtc(Path.Combine(dir, f.Name))).ToList());
    }
}
