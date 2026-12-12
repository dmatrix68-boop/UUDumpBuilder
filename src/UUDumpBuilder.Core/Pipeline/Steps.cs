using System.Text.RegularExpressions;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Processes;
using UUDumpBuilder.Core.Wim;

namespace UUDumpBuilder.Core.Pipeline;

/// <summary>Schreibt ConvertConfig.ini (und ggf. CustomAppsList.txt) ins Arbeitsverzeichnis.</summary>
public sealed class WriteConfigStep(ConvertOptions options) : IBuildStep
{
    public string Id => "config";
    public string Title => "Konfiguration schreiben";
    public double Weight => 1;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        await ConvertConfigWriter.WriteAsync(options, context.WorkDirectory, ct);
        context.Log.Log(LogLevel.Info, "app", Id, $"ConvertConfig.ini → {context.WorkDirectory}");
        progress.Report(new StepProgress(1));
    }
}

/// <summary>
/// Stufe 1: ruft den bewährten uup-converter-wimlib (convert-UUP.cmd) auf und streamt dessen Ausgabe.
/// Die Phasen des Skripts (WinRE, boot.wim, Updates, Mount/Unmount …) erscheinen als Unterschritte;
/// der Gesamtfortschritt richtet sich nach den abgeschlossenen Phasen, nicht nach einzelnen DISM-Balken.
/// </summary>
public sealed class ConverterStep(ConvertOptions? options = null, int? build = null) : IBuildStep
{
    /// <summary>Ab diesem Build setzt convert-UUP.cmd „LCUwinre“ fest auf 0 (WinRE bekommt nur das SafeOS-Update).</summary>
    public const int LcuWinReLastSupportedBuild = 26051;

    public string Id => "convert";
    public string Title => "UUP → ISO konvertieren";
    public double Weight => 50;

    /// <summary>Hauptnummer aus „29716.1013“, sonst null.</summary>
    public static int? MajorBuild(string? build) =>
        int.TryParse(build?.Split('.')[0], out var n) ? n : null;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        var script = Path.Combine(context.WorkDirectory, "convert-UUP.cmd");
        if (!File.Exists(script))
        {
            throw new FileNotFoundException("convert-UUP.cmd fehlt im Arbeitsverzeichnis (Converter noch nicht entpackt).", script);
        }

        var environment = new Dictionary<string, string>();
        SelectDism(script, environment, context);
        if (options is { LcuWinRE: true, SkipWinRE: false } && build > LcuWinReLastSupportedBuild)
        {
            context.Log.Log(LogLevel.Warning, "app", Id,
                $"„LCU auch in WinRE“ wird ab Build {LcuWinReLastSupportedBuild + 1} vom Converter nicht unterstützt – WinRE erhält nur das SafeOS-Update, das LCU nur boot.wim.");
        }

        await RunWithTrackerAsync(
            options,
            build,
            progress,
            onLine => ProcessRunner.RunAsync(
                Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                "/c convert-UUP.cmd",
                context.WorkDirectory,
                context.Log,
                "converter",
                Id,
                onLine,
                ct,
                environment));
    }

    /// <summary>System-DISM statt ADK-DISM erzwingen (Standard) und die verwendete Version ins Livelog schreiben.</summary>
    private void SelectDism(string script, Dictionary<string, string> environment, BuildContext context)
    {
        var system = DismSelection.SystemDismVersion() ?? "?";
        var adk = DismSelection.AdkDismVersion();
        if (adk is null)
        {
            context.Log.Log(LogLevel.Info, "app", Id, $"DISM: System {system} (kein Windows ADK installiert)");
            return;
        }

        if (options?.UseSystemDism == false)
        {
            context.Log.Log(LogLevel.Info, "app", Id, $"DISM: Windows ADK {adk} (System-DISM {system} abgewählt)");
            return;
        }

        if (DismSelection.PatchScript(script))
        {
            environment[DismSelection.SwitchVariable] = "1";
            context.Log.Log(LogLevel.Info, "app", Id, $"DISM: System {system} (Windows ADK {adk} wird nicht verwendet)");
        }
        else
        {
            context.Log.Log(LogLevel.Warning, "app", Id,
                $"DISM: Stelle für die ADK-Erkennung in convert-UUP.cmd nicht gefunden – der Converter nimmt die ADK-DISM {adk}.");
        }
    }

    /// <summary>Führt <paramref name="run"/> aus und meldet dabei die erkannten Phasen als Fortschritt.</summary>
    internal static async Task RunWithTrackerAsync(ConvertOptions? options, int? build, IProgress<StepProgress> progress, Func<Action<string>, Task<int>> run)
    {
        var tracker = new ConverterPhaseTracker(ConverterPhaseTracker.Plan(options, build));
        var gate = new object();
        var lastReport = DateTimeOffset.MinValue;
        var finished = false;

        void Report(bool force)
        {
            var now = DateTimeOffset.Now;
            if (!force && now - lastReport < TimeSpan.FromMilliseconds(150))
            {
                return; // DISM meldet sehr oft – die Oberfläche braucht nicht jede Zwischenstufe
            }

            lastReport = now;
            var phases = tracker.Snapshot(now);
            var detail = tracker.Current ?? (finished ? $"{phases.Count} Phasen" : "läuft …");
            progress.Report(new StepProgress(tracker.Fraction, detail, null, phases));
        }

        // Alle geplanten Phasen sofort zeigen, damit man sieht, was noch kommt.
        progress.Report(new StepProgress(0, "startet …", null, tracker.Snapshot(DateTimeOffset.Now)));
        var exit = await run(line =>
        {
            lock (gate)
            {
                var before = tracker.Current;
                if (tracker.Feed(line, DateTimeOffset.Now))
                {
                    Report(force: tracker.Current != before);
                }
            }
        });

        lock (gate)
        {
            tracker.Finish(DateTimeOffset.Now, exit == 0);
            finished = true;
            Report(force: true);
        }

        if (exit != 0)
        {
            throw new InvalidOperationException($"convert-UUP.cmd endete mit Code {exit}.");
        }
    }
}

/// <summary>Stufe 2: ESD-Export selbst per wimlib (Priorität 3).</summary>
public sealed class EsdExportStep(string sourceWim, string destinationEsd) : IBuildStep
{
    public string Id => "esd";
    public string Title => "install.wim → install.esd (wimlib)";
    public double Weight => 30;

    public Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct) =>
        EsdExporter.ExportToEsdAsync(sourceWim, destinationEsd, context.Log, Id, progress, ct: ct);
}

/// <summary>Simulierter Schritt für den Demo-Lauf der Oberfläche (kein Download, keine Änderungen am System).</summary>
public sealed class SimulatedStep(string id, string title, double weight, TimeSpan duration, string source, params string[] logLines) : IBuildStep
{
    public string Id => id;
    public string Title => title;
    public double Weight => weight;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        const int ticks = 50;
        for (var i = 1; i <= ticks; i++)
        {
            await Task.Delay(duration / ticks, ct);
            var fraction = (double)i / ticks;
            progress.Report(new StepProgress(fraction, $"{fraction:P0}", source == "aria2" ? 35_000_000 + Random.Shared.Next(-5_000_000, 5_000_000) : null));
            if (logLines.Length > 0 && i % Math.Max(1, ticks / logLines.Length) == 0)
            {
                var idx = Math.Min(logLines.Length - 1, i / Math.Max(1, ticks / logLines.Length) - 1);
                var line = logLines[idx];
                var level = line.StartsWith("WARN", StringComparison.Ordinal) ? LogLevel.Warning : LogLevel.Info;
                context.Log.Log(level, source, Id, line);
            }
        }
    }

    public static IReadOnlyList<IBuildStep> DemoSteps() =>
    [
        new SimulatedStep("api", "Dateiliste von UUP dump holen", 2, TimeSpan.FromSeconds(2), "api",
            "GET get.php?id=…&lang=de-de&edition=PROFESSIONAL", "152 Dateien, 11,57 GiB"),
        new SimulatedStep("download", "UUP-Set herunterladen (aria2)", 35, TimeSpan.FromSeconds(12), "aria2",
            "[#1] Microsoft-Windows-Client-Features-Package.esd 34 MiB/s", "[#2] Core_de-de.esd 41 MiB/s",
            "WARN: Verbindung zurückgesetzt, neuer Versuch (1/5)", "[#5] Windows11.0-KB-…-x64.msu 38 MiB/s", "Download abgeschlossen, SHA-1 geprüft"),
        new SimulatedConverterStep(),
    ];
}

/// <summary>
/// Demo: spielt typische Ausgaben von convert-UUP.cmd ab (Phasen, DISM-Balken, Farbcodes) – gleiche Auswertung
/// wie beim echten Converter, aber ohne Adminrechte und ohne Änderungen am System.
/// </summary>
public sealed class SimulatedConverterStep : IBuildStep
{
    public string Id => "convert";
    public string Title => "UUP → ISO konvertieren";
    public double Weight => 50;

    public Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct) =>
        ConverterStep.RunWithTrackerAsync(new ConvertOptions(), null, progress, async onLine =>
        {
            foreach (var line in Script())
            {
                await Task.Delay(ConverterPhaseTracker.IsProgressLine(line) ? 150 : 300, ct);
                var clean = ConverterPhaseTracker.StripAnsi(line);
                var isProgress = ConverterPhaseTracker.IsProgressLine(clean);
                context.Log.Write(new LogEntry(DateTimeOffset.Now, LogLevel.Info, "converter", Id, clean) { IsProgress = isProgress });
                onLine(clean);
            }

            return 0;
        });

    private static IEnumerable<string> Script()
    {
        const string esc = "\u001b";
        IEnumerable<string> Bar(int step = 10) =>
            Enumerable.Range(0, 100 / step + 1).Select(i =>
            {
                var pct = i * step;
                var filled = new string('=', pct / 4);
                return $"[{filled.PadRight(25)}{pct,5:0.0}%{new string('=', pct / 4).PadRight(25)}]";
            });

        yield return "=== Checking UUP Info . . .";
        yield return "Build: 26340.10147  Arch: x64  Lang: de-de";
        yield return "=== Creating Setup Media Layout . . .";
        yield return "=== Creating install.wim . . .";
        yield return "Applying image";
        foreach (var b in Bar()) yield return b;
        yield return "The operation completed successfully.";
        yield return "=== Creating winre.wim . . .";
        yield return "Exporting image";
        foreach (var b in Bar(20)) yield return b;
        yield return "=== Adding winre.wim to install.wim . . .";
        yield return "=== Updating install.wim / 1 image{s} . . .";
        yield return "Mounting image";
        foreach (var b in Bar()) yield return b;
        yield return "The operation completed successfully.";
        yield return $"{esc}[100;97m=== Adding Microsoft Edge . . .{esc}[0m";
        yield return "Deployment Image Servicing and Management tool";
        yield return "Version: 10.0.28000.1";
        yield return "Image Version: 10.0.26100.6";
        foreach (var b in Bar(5)) yield return b;
        yield return "The operation completed successfully.";
        yield return $"{esc}[100;97m=== Adding Apps . . .{esc}[0m";
        yield return "Microsoft.NET.Native.Framework.x64.2.2";
        yield return "Microsoft.VCLibs.x64.14.00.Desktop";
        yield return "Microsoft.WindowsStore_8wekyb3d8bbwe";
        yield return "Microsoft.WindowsCalculator_8wekyb3d8bbwe";
        yield return "=== Adding Updates . . .";
        foreach (var b in Bar(5)) yield return b;
        yield return "=== Running DISM Cleanup . . .";
        foreach (var b in Bar()) yield return b;
        yield return "Unmounting image";
        foreach (var b in Bar(20)) yield return b;
        yield return "The operation completed successfully.";
        yield return "=== Rebuilding install.wim . . .";
        yield return "=== Creating boot.wim . . .";
        foreach (var b in Bar(20)) yield return b;
        yield return "=== Converting install.wim to install.esd . . .";
        for (var p = 0; p <= 100; p += 10)
        {
            yield return $"Archiving file data: {p * 60} MiB of 6000 MiB ({p}%) done";
        }

        yield return "=== Creating ISO . . .";
        yield return "26340.10147_amd64_de-de_PROFESSIONAL.iso";
        yield return "Done.";
    }
}
