using ManagedWimLib;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Pipeline;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.Core.Wim;

/// <summary>
/// Exportiert alle Images eines WIM als solid komprimiertes ESD (LZMS) mit wimlib – entspricht
/// <c>wimlib-imagex export install.wim all install.esd --solid --threads=N</c>, aber mit exakten Fortschrittsmeldungen.
/// </summary>
public static class EsdExporter
{
    private static readonly Lock InitLock = new();
    private static bool _initialized;

    /// <summary>Lädt die native libwim-15.dll passend zur Prozessarchitektur.</summary>
    public static void EnsureInitialized()
    {
        lock (InitLock)
        {
            if (_initialized)
            {
                return;
            }

            var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
            {
                System.Runtime.InteropServices.Architecture.Arm64 => "win-arm64",
                System.Runtime.InteropServices.Architecture.X86 => "win-x86",
                _ => "win-x64",
            };
            var candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "runtimes", arch, "native", "libwim-15.dll"),
                Path.Combine(AppContext.BaseDirectory, "libwim-15.dll"),
            };
            var lib = candidates.FirstOrDefault(File.Exists)
                ?? throw new FileNotFoundException(Localizer.T("wimlib-missing"), candidates[0]);

            ManagedWimLib.Wim.GlobalInit(lib, InitFlags.None);
            _initialized = true;
        }
    }

    public static Task ExportToEsdAsync(
        string sourceWim,
        string destinationEsd,
        ILogSink log,
        string? stepId,
        IProgress<StepProgress> progress,
        int threads = 0,
        CancellationToken ct = default) => Task.Run(() =>
    {
        EnsureInitialized();
        var numThreads = threads > 0 ? (uint)threads : (uint)Environment.ProcessorCount;
        log.Log(LogLevel.Info, "wimlib", stepId, $"Export {Path.GetFileName(sourceWim)} → {Path.GetFileName(destinationEsd)} (LZMS solid, {numThreads} Threads)");

        using var src = ManagedWimLib.Wim.OpenWim(sourceWim, OpenFlags.None);
        using var dest = ManagedWimLib.Wim.CreateNewWim(CompressionType.LZMS);
        dest.SetOutputPackCompressionType(CompressionType.LZMS);

        var lastPercent = -1;
        CallbackStatus OnProgress(ProgressMsg msg, object? info, object? _)
        {
            if (ct.IsCancellationRequested)
            {
                return CallbackStatus.Abort;
            }

            if (msg == ProgressMsg.WriteStreams && info is WriteStreamsProgress w && w.TotalBytes > 0)
            {
                var fraction = (double)w.CompletedBytes / w.TotalBytes;
                progress.Report(new StepProgress(fraction, $"{w.CompletedBytes / 1048576:N0} / {w.TotalBytes / 1048576:N0} MiB"));
                var percent = (int)(fraction * 100);
                if (percent / 5 != lastPercent / 5)
                {
                    lastPercent = percent;
                    log.Log(LogLevel.Info, "wimlib", stepId, Localizer.T("wimlib-compress", percent));
                }
            }

            return CallbackStatus.Continue;
        }

        dest.RegisterCallback(OnProgress);
        src.ExportImage(ManagedWimLib.Wim.AllImages, dest, null!, null!, ExportFlags.None); // null = Namen/Beschreibungen übernehmen
        dest.Write(destinationEsd, ManagedWimLib.Wim.AllImages, WriteFlags.Solid, numThreads);
        ct.ThrowIfCancellationRequested();
        log.Log(LogLevel.Success, "wimlib", stepId, Localizer.T("wimlib-done", new FileInfo(destinationEsd).Length / 1048576));
    }, ct);
}
