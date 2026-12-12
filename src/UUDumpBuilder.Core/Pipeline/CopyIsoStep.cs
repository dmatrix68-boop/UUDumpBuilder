using UUDumpBuilder.Core.Logging;

namespace UUDumpBuilder.Core.Pipeline;

/// <summary>
/// Kopiert das fertige ISO aus dem Arbeitsordner in einen Ausgabeordner – beim Build in der Windows-Sandbox
/// ist das der eingebundene Host-Ordner.
/// </summary>
public sealed class CopyIsoStep(string outputDirectory, string? displayPath = null) : IBuildStep
{
    public string Id => "copyiso";
    public string Title => "ISO in den Ausgabeordner kopieren";
    public double Weight => 3;

    public async Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct)
    {
        var isos = Directory.GetFiles(context.WorkDirectory, "*.iso", SearchOption.TopDirectoryOnly);
        if (isos.Length == 0)
        {
            throw new FileNotFoundException($"Im Arbeitsordner {context.WorkDirectory} wurde kein ISO gefunden.");
        }

        Directory.CreateDirectory(outputDirectory);
        var total = isos.Sum(f => new FileInfo(f).Length);
        long done = 0;
        var buffer = new byte[4 * 1024 * 1024];

        foreach (var iso in isos)
        {
            var target = Path.Combine(outputDirectory, Path.GetFileName(iso));
            context.Log.Log(LogLevel.Info, "app", Id, $"{Path.GetFileName(iso)} → {displayPath ?? outputDirectory}");

            await using (var src = new FileStream(iso, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan | FileOptions.Asynchronous))
            await using (var dst = new FileStream(target + ".part", FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous))
            {
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    progress.Report(new StepProgress((double)done / total, $"{done / 1073741824.0:N2} / {total / 1073741824.0:N2} GiB"));
                }
            }

            File.Move(target + ".part", target, overwrite: true);
        }

        context.Log.Log(LogLevel.Success, "app", Id,
            $"ISO liegt im Ausgabeordner{(displayPath is null ? "" : $" ({displayPath})")}. Die Sandbox kann jetzt geschlossen werden.");
        progress.Report(new StepProgress(1, $"{isos.Length} ISO, {total / 1073741824.0:N2} GiB"));
    }
}
