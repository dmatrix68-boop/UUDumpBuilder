using System.Diagnostics;
using UUDumpBuilder.Core.Logging;

namespace UUDumpBuilder.Core.Pipeline;

public enum StepState
{
    Pending,
    Running,
    Completed,
    Skipped,
    Failed,
    Canceled,
}

/// <summary>Fortschritt eines Schritts. <see cref="Fraction"/> null bedeutet „unbestimmt“.</summary>
public sealed record StepProgress(double? Fraction, string? Detail = null, double? BytesPerSecond = null);

/// <summary>Gemeinsamer Zustand eines Build-Laufs.</summary>
public sealed class BuildContext(string workDirectory, ILogSink log)
{
    public string WorkDirectory { get; } = workDirectory;
    public ILogSink Log { get; } = log;
    public IDictionary<string, object> Items { get; } = new Dictionary<string, object>();
}

/// <summary>Ein Baustein des Builds (Download, Konvertierung, ESD-Export, …).</summary>
public interface IBuildStep
{
    string Id { get; }
    string Title { get; }

    /// <summary>Relatives Gewicht für Gesamtfortschritt und Restzeit (z. B. Download 40, ESD 30).</summary>
    double Weight { get; }

    Task RunAsync(BuildContext context, IProgress<StepProgress> progress, CancellationToken ct);
}

public sealed class StepStateChangedEventArgs(IBuildStep step, StepState state, TimeSpan? duration, Exception? error) : EventArgs
{
    public IBuildStep Step { get; } = step;
    public StepState State { get; } = state;
    public TimeSpan? Duration { get; } = duration;
    public Exception? Error { get; } = error;
}

public sealed class StepProgressEventArgs(IBuildStep step, StepProgress progress, double overallFraction, TimeSpan? remaining) : EventArgs
{
    public IBuildStep Step { get; } = step;
    public StepProgress Progress { get; } = progress;
    public double OverallFraction { get; } = overallFraction;
    public TimeSpan? Remaining { get; } = remaining;
}

/// <summary>Führt die Schritte nacheinander aus und meldet Zustand, Fortschritt und geschätzte Restzeit.</summary>
public sealed class BuildPipeline(IReadOnlyList<IBuildStep> steps)
{
    public IReadOnlyList<IBuildStep> Steps { get; } = steps;

    public event EventHandler<StepStateChangedEventArgs>? StepStateChanged;
    public event EventHandler<StepProgressEventArgs>? ProgressChanged;

    public async Task<bool> RunAsync(BuildContext context, CancellationToken ct)
    {
        var totalWeight = Steps.Sum(s => s.Weight);
        var doneWeight = 0.0;
        var total = Stopwatch.StartNew();

        foreach (var step in Steps)
        {
            if (ct.IsCancellationRequested)
            {
                Raise(step, StepState.Canceled, null, null);
                continue;
            }

            Raise(step, StepState.Running, null, null);
            context.Log.Log(LogLevel.Info, "app", step.Id, $"▶ {step.Title}");
            var sw = Stopwatch.StartNew();
            var baseWeight = doneWeight;

            var progress = new Progress<StepProgress>(p =>
            {
                var overall = totalWeight > 0 ? (baseWeight + step.Weight * (p.Fraction ?? 0)) / totalWeight : 0;
                TimeSpan? remaining = overall > 0.02
                    ? TimeSpan.FromSeconds(total.Elapsed.TotalSeconds * (1 - overall) / overall)
                    : null;
                ProgressChanged?.Invoke(this, new StepProgressEventArgs(step, p, overall, remaining));
            });

            try
            {
                await step.RunAsync(context, progress, ct);
                doneWeight += step.Weight;
                context.Log.Log(LogLevel.Success, "app", step.Id, $"✔ {step.Title} ({sw.Elapsed:mm\\:ss})");
                Raise(step, StepState.Completed, sw.Elapsed, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                context.Log.Log(LogLevel.Warning, "app", step.Id, $"Abgebrochen: {step.Title}");
                Raise(step, StepState.Canceled, sw.Elapsed, null);
                return false;
            }
            catch (Exception ex)
            {
                context.Log.Log(LogLevel.Error, "app", step.Id, $"✖ {step.Title}: {ex.Message}");
                Raise(step, StepState.Failed, sw.Elapsed, ex);
                return false;
            }
        }

        return true;
    }

    private void Raise(IBuildStep step, StepState state, TimeSpan? duration, Exception? error) =>
        StepStateChanged?.Invoke(this, new StepStateChangedEventArgs(step, state, duration, error));
}
