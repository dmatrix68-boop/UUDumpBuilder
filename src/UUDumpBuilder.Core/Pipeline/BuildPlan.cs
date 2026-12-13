using System.Security.Principal;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Downloads;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Text;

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

    /// <summary>Standard-Basisordner für Arbeitsordner.</summary>
    public const string DefaultWorkRoot = @"C:\UUDumpBuilder";

    /// <summary>Name des Build-Unterordners, z. B. „29716.1013_amd64_de-de“ (ohne Leerzeichen und ungültige Zeichen).</summary>
    public static string WorkFolderName(string build, string arch, string? language)
    {
        var name = $"{build}_{arch}_{language ?? "xx-xx"}";
        foreach (var c in Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', ' ' }))
        {
            name = name.Replace(c, '_');
        }

        return name;
    }

    /// <summary>
    /// Arbeitsordner für einen gewählten Build: Der Basisordner des Benutzers bleibt, der Build-Unterordner wird angehängt.
    /// Endet <paramref name="current"/> schon auf den zuletzt vorgeschlagenen Unterordner (<paramref name="previousName"/>),
    /// wird dieser ersetzt statt verschachtelt. Ohne Angabe gilt <see cref="DefaultWorkRoot"/>.
    /// </summary>
    public static string SuggestWorkDirectory(string? current, string? previousName, string name)
    {
        var basePath = string.IsNullOrWhiteSpace(current) ? DefaultWorkRoot : current.Trim().TrimEnd('\\', '/');
        var cut = basePath.LastIndexOfAny(['\\', '/']);
        var last = cut >= 0 ? basePath[(cut + 1)..] : basePath;
        if (previousName is not null && string.Equals(last, previousName, StringComparison.OrdinalIgnoreCase))
        {
            basePath = cut > 0 ? basePath[..cut] : DefaultWorkRoot;
        }

        if (basePath.Length == 0)
        {
            basePath = DefaultWorkRoot;
        }

        return basePath + "\\" + name;
    }

    /// <summary>Der Converter (cmd-Skript) verträgt keine Leerzeichen im Pfad.</summary>
    public static string? ValidateWorkDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Localizer.T("workdir-empty");
        }

        if (path.Contains(' '))
        {
            return Localizer.T("workdir-spaces");
        }

        return Path.IsPathFullyQualified(path) ? null : Localizer.T("workdir-relative");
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
    public string Title => Localizer.T("step-files");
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
        progress.Report(new StepProgress(null, Localizer.T("files-main")));
        var main = await api.GetFilesAsync(request.Build.Uuid, request.Language, request.Editions, ct);
        context.Log.Log(LogLevel.Info, "api", Id, Localizer.T("files-summary", main.UpdateName, main.Files.Count, main.TotalSize / 1073741824.0));

        var files = main.Files.ToList();
        if (!request.DownloadOnly && !request.Options.SkipApps)
        {
            progress.Report(new StepProgress(0.5, Localizer.T("files-apps-progress")));
            try
            {
                var apps = await api.GetFilesAsync(request.Build.Uuid, "neutral", ["app"], ct);
                var known = files.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var added = apps.Files.Where(f => known.Add(f.Name)).ToList();
                files.AddRange(added);
                context.Log.Log(LogLevel.Info, "api", Id, Localizer.T("files-apps", added.Count, added.Sum(f => f.Size) / 1073741824.0));
            }
            catch (UupDumpApiException ex)
            {
                // Ältere Builds haben kein separates App-Paket.
                context.Log.Log(LogLevel.Warning, "api", Id, Localizer.T("files-no-apps", ex.Message));
            }
        }

        if (files.Count == 0)
        {
            throw new InvalidOperationException(Localizer.T("files-none"));
        }

        var expiring = files.Where(f => f.Expires is { } e && e < DateTimeOffset.Now.AddMinutes(30)).ToList();
        if (expiring.Count > 0)
        {
            context.Log.Log(LogLevel.Warning, "api", Id, Localizer.T("files-expiring", expiring.Count));
        }

        context.Items[BuildPlan.FileSetKey] = files;
        progress.Report(new StepProgress(1, Localizer.T("files-count", files.Count, files.Sum(f => f.Size) / 1073741824.0)));
    }
}

/// <summary>Lädt aria2 (falls nötig) und damit alle Dateien nach &lt;Arbeitsordner&gt;\UUPs.</summary>
public sealed class DownloadUupStep(Aria2Options? options = null) : IBuildStep
{
    public string Id => "download";
    public string Title => Localizer.T("step-download");
    public double Weight => 45;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        if (!context.Items.TryGetValue(BuildPlan.FileSetKey, out var o) || o is not IReadOnlyList<UupFile> files)
        {
            throw new InvalidOperationException(Localizer.T("download-no-list"));
        }

        progress.Report(new StepProgress(null, Localizer.T("download-prepare")));
        var aria2 = await new ToolProvisioner().EnsureAsync(ToolProvisioner.Aria2, context.Log, Id, ct);
        await new Aria2Downloader(aria2, options).DownloadAsync(
            files, Path.Combine(context.WorkDirectory, BuildPlan.UupFolder), context.Log, Id, progress, ct);
    }
}

/// <summary>Lädt 7zr und den uup-converter-wimlib und entpackt ihn ins Arbeitsverzeichnis.</summary>
public sealed class PrepareConverterStep : IBuildStep
{
    public string Id => "converter";
    public string Title => Localizer.T("step-converter");
    public double Weight => 1;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        if (!BuildPlan.IsAdministrator())
        {
            throw new UnauthorizedAccessException(
                Localizer.T("converter-needs-admin"));
        }

        progress.Report(new StepProgress(null));
        await new ToolProvisioner().ExtractConverterAsync(context.WorkDirectory, context.Log, Id, ct);
        progress.Report(new StepProgress(1));
    }
}
