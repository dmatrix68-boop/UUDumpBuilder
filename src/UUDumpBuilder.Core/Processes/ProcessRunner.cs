using System.Diagnostics;
using System.Text;
using UUDumpBuilder.Core.Logging;

namespace UUDumpBuilder.Core.Processes;

/// <summary>Startet ein externes Programm und streamt stdout/stderr zeilenweise ins Livelog.</summary>
public static class ProcessRunner
{
    public static async Task<int> RunAsync(
        string fileName,
        string arguments,
        string workingDirectory,
        ILogSink log,
        string source,
        string? stepId,
        Action<string>? onLine = null,
        CancellationToken ct = default,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (environment is not null)
        {
            foreach (var (key, value) in environment)
            {
                psi.Environment[key] = value;
            }
        }

        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => Handle(e.Data, LogLevel.Info);
        p.ErrorDataReceived += (_, e) => Handle(e.Data, LogLevel.Warning);

        log.Log(LogLevel.Debug, source, stepId, $"$ {fileName} {arguments}");
        p.Start();
        p.StandardInput.Close(); // Skripte, die auf "pause" warten, laufen sofort weiter.
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        try
        {
            await p.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                p.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // bereits beendet
            }

            throw;
        }

        return p.ExitCode;

        void Handle(string? line, LogLevel level)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            // Farbcodes (ANSI) entfernen; reine Fortschrittsbalken ersetzen im Livelog die vorige Balkenzeile.
            var clean = Pipeline.ConverterPhaseTracker.StripAnsi(line);
            if (string.IsNullOrWhiteSpace(clean))
            {
                return;
            }

            var isProgress = Pipeline.ConverterPhaseTracker.IsProgressLine(clean);
            log.Write(new LogEntry(DateTimeOffset.Now, isProgress ? LogLevel.Info : Classify(clean, level), source, stepId, clean) { IsProgress = isProgress });
            onLine?.Invoke(clean);
        }
    }

    private static LogLevel Classify(string line, LogLevel fallback)
    {
        if (line.Contains("error", StringComparison.OrdinalIgnoreCase) || line.Contains("fehler", StringComparison.OrdinalIgnoreCase))
        {
            return LogLevel.Error;
        }

        if (line.Contains("warning", StringComparison.OrdinalIgnoreCase) || line.Contains("warnung", StringComparison.OrdinalIgnoreCase))
        {
            return LogLevel.Warning;
        }

        return fallback == LogLevel.Warning ? LogLevel.Info : fallback;
    }
}
