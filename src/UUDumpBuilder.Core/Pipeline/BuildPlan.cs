using System.Security.Principal;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Downloads;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Models;

namespace UUDumpBuilder.Core.Pipeline;

/// <summary>Was gebaut werden soll – das Ergebnis des Auswahl-Assistenten.</summary>
public sealed record BuildRequest(
    BuildInfo Build,
    string Language,
    IReadOnlyList<string> Editions,
    ConvertOptions Options,
    string WorkDirectory,
    bool DownloadOnly,
    string? OutputDirectory = null,
    string? OutputDisplayPath = null);

/// <summary>Stellt die Schritte für einen echten Build zusammen.</summary>
public static class BuildPlan
{
    public const string UupFolder = "UUPs";
    internal const string FileSetKey = "fileset";

    public static IReadOnlyList<IBuildStep> Create(BuildRequest request, UupDumpClient api)
    {
        var steps = new List<IBuildStep>
        {
            new FetchFileListStep(request, api),
            new DownloadUupStep(),
        };

        if (!request.DownloadOnly)
        {
            steps.Add(new PrepareConverterStep());
            steps.Add(new WriteConfigStep(request.Options));
            steps.Add(new ConverterStep(request.Options, ConverterStep.MajorBuild(request.Build.Build)));
            if (request.OutputDirectory is { } output && !request.Options.SkipIso)
            {
                steps.Add(new CopyIsoStep(output, request.OutputDisplayPath));
            }
        }

        return steps;
    }

    /// <summary>Der Converter (cmd-Skript) verträgt keine Leerzeichen im Pfad.</summary>
    public static string? ValidateWorkDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "Bitte einen Arbeitsordner angeben.";
        }

        if (path.Contains(' '))
        {
            return "Der Arbeitsordner darf keine Leerzeichen enthalten (Einschränkung des Converters).";
        }

        return Path.IsPathFullyQualified(path) ? null : "Bitte einen vollständigen Pfad angeben, z. B. C:\\UUDumpBuilder.";
    }

    public static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }
}

/// <summary>Holt die Dateiliste (UUP-Set plus Store-Apps) von der UUP-dump-API.</summary>
public sealed class FetchFileListStep(BuildRequest request, UupDumpClient api) : IBuildStep
{
    public string Id => "files";
    public string Title => "Dateiliste von UUP dump holen";
    public double Weight => 1;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        void OnWaiting(string msg) => context.Log.Log(LogLevel.Warning, "api", Id, msg);
        api.Waiting += OnWaiting;
        try
        {
            await RunCoreAsync(context, progress, ct);
        }
        finally
        {
            api.Waiting -= OnWaiting;
        }
    }

    private async Task RunCoreAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        progress.Report(new StepProgress(null, "Hauptpaket …"));
        var main = await api.GetFilesAsync(request.Build.Uuid, request.Language, request.Editions, ct);
        context.Log.Log(LogLevel.Info, "api", Id, $"{main.UpdateName}: {main.Files.Count} Dateien, {main.TotalSize / 1073741824.0:N2} GiB");

        var files = main.Files.ToList();
        if (!request.DownloadOnly && !request.Options.SkipApps)
        {
            progress.Report(new StepProgress(0.5, "Store-Apps …"));
            try
            {
                var apps = await api.GetFilesAsync(request.Build.Uuid, "neutral", ["app"], ct);
                var known = files.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var added = apps.Files.Where(f => known.Add(f.Name)).ToList();
                files.AddRange(added);
                context.Log.Log(LogLevel.Info, "api", Id, $"Store-Apps: {added.Count} Dateien, {added.Sum(f => f.Size) / 1073741824.0:N2} GiB");
            }
            catch (UupDumpApiException ex)
            {
                // Ältere Builds haben kein separates App-Paket.
                context.Log.Log(LogLevel.Warning, "api", Id, $"Keine separaten Store-Apps: {ex.Message}");
            }
        }

        if (files.Count == 0)
        {
            throw new InvalidOperationException("Die API hat keine Dateien geliefert.");
        }

        var expiring = files.Where(f => f.Expires is { } e && e < DateTimeOffset.Now.AddMinutes(30)).ToList();
        if (expiring.Count > 0)
        {
            context.Log.Log(LogLevel.Warning, "api", Id, $"{expiring.Count} Links laufen in weniger als 30 Minuten ab.");
        }

        context.Items[BuildPlan.FileSetKey] = files;
        progress.Report(new StepProgress(1, $"{files.Count} Dateien, {files.Sum(f => f.Size) / 1073741824.0:N2} GiB"));
    }
}

/// <summary>Lädt aria2 (falls nötig) und damit alle Dateien nach &lt;Arbeitsordner&gt;\UUPs.</summary>
public sealed class DownloadUupStep(Aria2Options? options = null) : IBuildStep
{
    public string Id => "download";
    public string Title => "UUP-Set herunterladen (aria2)";
    public double Weight => 45;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        if (!context.Items.TryGetValue(BuildPlan.FileSetKey, out var o) || o is not IReadOnlyList<UupFile> files)
        {
            throw new InvalidOperationException("Keine Dateiliste vorhanden.");
        }

        progress.Report(new StepProgress(null, "aria2 vorbereiten …"));
        var aria2 = await new ToolProvisioner().EnsureAsync(ToolProvisioner.Aria2, context.Log, Id, ct);
        await new Aria2Downloader(aria2, options).DownloadAsync(
            files, Path.Combine(context.WorkDirectory, BuildPlan.UupFolder), context.Log, Id, progress, ct);
    }
}

/// <summary>Lädt 7zr und den uup-converter-wimlib und entpackt ihn ins Arbeitsverzeichnis.</summary>
public sealed class PrepareConverterStep : IBuildStep
{
    public string Id => "converter";
    public string Title => "Converter bereitstellen";
    public double Weight => 1;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        if (!BuildPlan.IsAdministrator())
        {
            throw new UnauthorizedAccessException(
                "Für die Konvertierung sind Administratorrechte nötig. Bitte UUDumpBuilder als Administrator starten – die Downloads bleiben erhalten.");
        }

        progress.Report(new StepProgress(null));
        await new ToolProvisioner().ExtractConverterAsync(context.WorkDirectory, context.Log, Id, ct);
        progress.Report(new StepProgress(1));
    }
}
