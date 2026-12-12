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
/// Fortschritt ist hier noch unbestimmt; Prozentangaben in der Ausgabe werden übernommen, wenn vorhanden.
/// </summary>
public sealed partial class ConverterStep : IBuildStep
{
    public string Id => "convert";
    public string Title => "UUP → ISO konvertieren";
    public double Weight => 50;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        var script = Path.Combine(context.WorkDirectory, "convert-UUP.cmd");
        if (!File.Exists(script))
        {
            throw new FileNotFoundException("convert-UUP.cmd fehlt im Arbeitsverzeichnis (Converter noch nicht entpackt).", script);
        }

        progress.Report(new StepProgress(null, "läuft …"));
        var exit = await ProcessRunner.RunAsync(
            Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
            "/c convert-UUP.cmd",
            context.WorkDirectory,
            context.Log,
            "converter",
            Id,
            line =>
            {
                var m = PercentRegex().Match(line);
                if (m.Success && double.TryParse(m.Groups[1].Value, out var pct))
                {
                    progress.Report(new StepProgress(Math.Clamp(pct / 100, 0, 1), line.Trim()));
                }
            },
            ct);

        if (exit != 0)
        {
            throw new InvalidOperationException($"convert-UUP.cmd endete mit Code {exit}.");
        }
    }

    [GeneratedRegex(@"(\d{1,3}(?:\.\d+)?)\s?%")]
    private static partial Regex PercentRegex();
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
        new SimulatedStep("convert", "install.wim erzeugen", 20, TimeSpan.FromSeconds(8), "converter",
            "Creating Setup Media Layout", "Applying Professional image", "Exporting Core image"),
        new SimulatedStep("updates", "Updates integrieren (DISM)", 15, TimeSpan.FromSeconds(6), "dism",
            "Adding package Windows11.0-KB…-x64", "Image Version: 10.0.26300.10253"),
        new SimulatedStep("virtual", "Zusätzliche Editionen erzeugen", 10, TimeSpan.FromSeconds(5), "dism",
            "Enterprise", "Education", "ProfessionalWorkstation"),
        new SimulatedStep("esd", "install.wim → install.esd (wimlib)", 15, TimeSpan.FromSeconds(8), "wimlib",
            "LZMS solid, 16 Threads", "Komprimiere: 25 %", "Komprimiere: 50 %", "Komprimiere: 75 %", "ESD geschrieben: 5.912 MiB"),
        new SimulatedStep("iso", "ISO erstellen", 3, TimeSpan.FromSeconds(3), "converter",
            "26300.10253_amd64_de-de_PROFESSIONAL.iso"),
    ];
}
