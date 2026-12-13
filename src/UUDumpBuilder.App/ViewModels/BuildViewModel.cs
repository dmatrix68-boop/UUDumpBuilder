using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using UUDumpBuilder.Core.Logging;
using UUDumpBuilder.Core.Pipeline;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App.ViewModels;

public partial class StepViewModel(IBuildStep step) : ObservableObject
{
    public IBuildStep Step { get; } = step;
    public string Id => Step.Id;
    public string Title => Step.Title;

    [ObservableProperty]
    private StepState _state = StepState.Pending;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private bool _isIndeterminate;

    [ObservableProperty]
    private string? _detail;

    [ObservableProperty]
    private string? _durationText;

    /// <summary>Unterschritte (z. B. die Phasen des Converters).</summary>
    public ObservableCollection<SubStepViewModel> SubSteps { get; } = [];

    public void UpdateSubSteps(IReadOnlyList<SubStepSnapshot> snapshot)
    {
        for (var i = 0; i < snapshot.Count; i++)
        {
            if (i >= SubSteps.Count)
            {
                SubSteps.Add(new SubStepViewModel());
            }

            SubSteps[i].Apply(snapshot[i]);
        }
    }
}

public partial class SubStepViewModel : ObservableObject
{
    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private StepState _state;

    [ObservableProperty]
    private double _percent;

    [ObservableProperty]
    private bool _hasProgress;

    /// <summary>Ausstehende und übersprungene Phasen werden abgeblendet dargestellt.</summary>
    [ObservableProperty]
    private double _opacity = 1;

    [ObservableProperty]
    private string? _durationText;

    public void Apply(SubStepSnapshot s)
    {
        Title = s.Title;
        State = s.State;
        HasProgress = s.State == StepState.Running && s.Fraction is not null;
        Opacity = s.State is StepState.Pending or StepState.Skipped ? 0.5 : 1;
        Percent = (s.Fraction ?? 0) * 100;
        DurationText = s.Duration is { } d ? d.ToString(d.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss") : null;
    }
}

/// <summary>Build-Ansicht: Schritte, Gesamtfortschritt, Laufzeit und Livelog.</summary>
public partial class BuildViewModel : ObservableObject, ILogSink
{
    private const int MaxLogLines = 50_000;

    private readonly ConcurrentQueue<LogEntry> _pending = new();
    private readonly DispatcherTimer _flushTimer;
    private readonly DispatcherTimer _clockTimer;
    private readonly Stopwatch _elapsed = new();
    private CancellationTokenSource? _cts;

    public BuildViewModel()
    {
        LogView = CollectionViewSource.GetDefaultView(Log);
        LogView.Filter = FilterLog;

        _flushTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => FlushLog(), Dispatcher.CurrentDispatcher);
        _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => ElapsedText = _elapsed.Elapsed.ToString(@"hh\:mm\:ss"), Dispatcher.CurrentDispatcher);
        _flushTimer.Start();
    }

    public ObservableCollection<StepViewModel> Steps { get; } = [];
    public ObservableCollection<LogEntry> Log { get; } = [];
    public ICollectionView LogView { get; }

    /// <summary>Wird nach dem Anhängen neuer Zeilen ausgelöst (für Auto-Scroll in der View).</summary>
    public event EventHandler? LogAppended;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartDemoCommand), nameof(CancelCommand))]
    private bool _isRunning;

    [ObservableProperty]
    private double _overallPercent;

    [ObservableProperty]
    private string _elapsedText = "00:00:00";

    [ObservableProperty]
    private string? _speedText;

    [ObservableProperty]
    private string _statusText = Localizer.T("ui-build-ready");

    [ObservableProperty]
    private bool _autoScroll = true;

    [ObservableProperty]
    private string _logFilter = "";

    [ObservableProperty]
    private bool _showDebug;

    [ObservableProperty]
    private StepViewModel? _selectedStep;

    partial void OnLogFilterChanged(string value) => LogView.Refresh();
    partial void OnShowDebugChanged(bool value) => LogView.Refresh();
    partial void OnSelectedStepChanged(StepViewModel? value) => LogView.Refresh();

    public void Write(LogEntry entry) => _pending.Enqueue(entry);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartDemoAsync() => RunAsync(SimulatedStep.DemoSteps(), Path.Combine(Path.GetTempPath(), "UUDumpBuilder-Demo"));

    private bool CanStart() => !IsRunning;

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void ClearStepFilter() => SelectedStep = null;

    [RelayCommand]
    private void CopyLog() => Clipboard.SetText(FormatLog(LogView.Cast<LogEntry>()));

    [RelayCommand]
    private void SaveLog()
    {
        var dlg = new SaveFileDialog
        {
            FileName = $"UUDumpBuilder_{DateTime.Now:yyyyMMdd_HHmmss}.log",
            Filter = Localizer.T("ui-build-log-filter-dialog"),
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, FormatLog(Log), Encoding.UTF8);
        }
    }

    public async Task RunAsync(IReadOnlyList<IBuildStep> steps, string workDirectory)
    {
        Directory.CreateDirectory(workDirectory);
        Steps.Clear();
        Log.Clear();
        foreach (var s in steps)
        {
            Steps.Add(new StepViewModel(s));
        }

        var pipeline = new BuildPipeline(steps);
        pipeline.StepStateChanged += (_, e) =>
        {
            var vm = Steps.First(s => s.Step == e.Step);
            vm.State = e.State;
            if (e.State == StepState.Running)
            {
                StatusText = e.Step.Title;
            }

            if (e.State == StepState.Completed)
            {
                vm.Percent = 100;
                vm.IsIndeterminate = false;
            }

            if (e.Duration is { } d)
            {
                vm.DurationText = d.ToString(@"mm\:ss");
            }
        };
        pipeline.ProgressChanged += (_, e) =>
        {
            var vm = Steps.First(s => s.Step == e.Step);
            vm.IsIndeterminate = e.Progress.Fraction is null;
            vm.Percent = (e.Progress.Fraction ?? 0) * 100;
            vm.Detail = e.Progress.Detail;
            if (e.Progress.SubSteps is { } subs)
            {
                vm.UpdateSubSteps(subs);
            }

            OverallPercent = e.OverallFraction * 100;
            SpeedText = e.Progress.BytesPerSecond is { } bps ? $"{bps / 1048576:N1} MiB/s" : null;
        };

        _cts = new CancellationTokenSource();
        IsRunning = true;
        OverallPercent = 0;
        _elapsed.Restart();
        _clockTimer.Start();
        try
        {
            var ok = await pipeline.RunAsync(new BuildContext(workDirectory, this), _cts.Token);
            StatusText = Localizer.T(ok ? "ui-build-done" : _cts.IsCancellationRequested ? "ui-build-canceled" : "ui-build-failed");
            if (ok)
            {
                OverallPercent = 100;
            }
        }
        finally
        {
            _elapsed.Stop();
            _clockTimer.Stop();
            ElapsedText = _elapsed.Elapsed.ToString(@"hh\:mm\:ss");
            SpeedText = null;
            IsRunning = false;
            _cts.Dispose();
            _cts = null;
            FlushLog();
        }
    }

    private void FlushLog()
    {
        if (_pending.IsEmpty)
        {
            return;
        }

        while (_pending.TryDequeue(out var e))
        {
            // Fortschrittsbalken (DISM, wimlib) füllen sich in einer Zeile statt je Prozentschritt eine neue anzulegen.
            if (e.IsProgress && Log.Count > 0 && Log[^1] is { IsProgress: true } last && last.Source == e.Source && last.StepId == e.StepId)
            {
                Log[^1] = e;
            }
            else
            {
                Log.Add(e);
            }
        }

        while (Log.Count > MaxLogLines)
        {
            Log.RemoveAt(0);
        }

        LogAppended?.Invoke(this, EventArgs.Empty);
    }

    private bool FilterLog(object o)
    {
        if (o is not LogEntry e)
        {
            return false;
        }

        if (!ShowDebug && e.Level == LogLevel.Debug)
        {
            return false;
        }

        if (SelectedStep is not null && e.StepId != SelectedStep.Id)
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(LogFilter)
               || e.Message.Contains(LogFilter, StringComparison.OrdinalIgnoreCase)
               || e.Source.Contains(LogFilter, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatLog(IEnumerable<LogEntry> entries) =>
        string.Join(Environment.NewLine, entries.Select(e => $"{e.Time:HH:mm:ss.fff} [{e.Level,-7}] {e.Source,-9} {e.Message}"));
}
