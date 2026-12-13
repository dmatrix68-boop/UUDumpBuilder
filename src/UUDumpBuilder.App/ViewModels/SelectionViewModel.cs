using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Config;
using UUDumpBuilder.Core.Editions;
using UUDumpBuilder.Core.Models;
using UUDumpBuilder.Core.Pipeline;
using Architecture = UUDumpBuilder.Core.Models.Architecture;
using UUDumpBuilder.App.Services;
using System.IO;
using System.Windows;
using UUDumpBuilder.Core.Sandbox;
using UUDumpBuilder.Core.Text;

namespace UUDumpBuilder.App.ViewModels;

public partial class SelectableItem : ObservableObject
{
    public SelectableItem(string code, string displayName, string? requires = null)
    {
        Code = code;
        DisplayName = displayName;
        Requires = requires;
    }

    public string Code { get; }
    public string DisplayName { get; }

    /// <summary>Nur bei virtuellen Editionen: benötigte Basis-Edition.</summary>
    public string? Requires { get; }

    /// <summary>„benötigt PROFESSIONAL“ bzw. „requires PROFESSIONAL“, sonst leer.</summary>
    public string RequiresText => Requires is null ? "" : Localizer.T("ui-sel-requires", Requires);

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isAvailable = true;
}

public sealed record ChannelOption(ReleaseChannel Channel, string Name, string Description);

/// <summary>Der Auswahl-Assistent (Schritte 1–4 aus KONZEPT.md, Abschnitt 5.1).</summary>
public partial class SelectionViewModel : ObservableObject
{
    private readonly UupDumpClient _api = new();

    public SelectionViewModel()
    {
        _selectedChannel = Channels[0];
        foreach (var v in VirtualEditions.All)
        {
            var item = new SelectableItem(v.Code, v.DisplayName, v.RequiredBase) { IsAvailable = false };
            item.PropertyChanged += OnVirtualEditionChanged;
            VirtualEditionItems.Add(item);
        }
    }

    // ── Schritt 1: Build ─────────────────────────────────────────────
    public IReadOnlyList<ChannelOption> Channels { get; } =
    [
        new(ReleaseChannel.Retail, ReleaseChannel.Retail.DisplayName(), Localizer.T("ui-channel-retail")),
        new(ReleaseChannel.ReleasePreview, ReleaseChannel.ReleasePreview.DisplayName(), Localizer.T("ui-channel-release-preview")),
        new(ReleaseChannel.Beta, ReleaseChannel.Beta.DisplayName(), Localizer.T("ui-channel-beta")),
        new(ReleaseChannel.Dev, ReleaseChannel.Dev.DisplayName(), Localizer.T("ui-channel-dev")),
        new(ReleaseChannel.Canary, ReleaseChannel.Canary.DisplayName(), Localizer.T("ui-channel-canary")),
    ];

    public IReadOnlyList<VersionPreset> VersionPresets { get; } = VersionCatalog.All;

    /// <summary>Zuletzt gewählte Version (wird hervorgehoben).</summary>
    [ObservableProperty]
    private VersionPreset? _selectedPreset;

    [ObservableProperty]
    private ChannelOption? _selectedChannel;

    [ObservableProperty]
    private bool _isArm64;

    [ObservableProperty]
    private string _searchText = "";

    public ObservableCollection<BuildInfo> Builds { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private BuildInfo? _selectedBuild;

    // ── Schritt 2: Sprache ───────────────────────────────────────────
    public ObservableCollection<LanguageInfo> Languages { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private LanguageInfo? _selectedLanguage;

    // ── Schritt 3: Editionen ─────────────────────────────────────────
    public ObservableCollection<SelectableItem> EditionItems { get; } = [];
    public ObservableCollection<SelectableItem> VirtualEditionItems { get; } = [];

    // ── Schritt 4: Optionen ──────────────────────────────────────────
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private ConvertOptions _options = new();

    public IReadOnlyList<AppsLevel> AppsLevels { get; } = Enum.GetValues<AppsLevel>();

    // ── Status / Zusammenfassung ─────────────────────────────────────
    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private UupFileSet? _fileSet;

    public string Summary
    {
        get
        {
            var editions = EditionItems.Where(e => e.IsSelected).Select(e => e.DisplayName)
                .Concat(VirtualEditionItems.Where(e => e.IsSelected).Select(e => e.DisplayName))
                .ToList();
            var size = FileSet is { } fs
                ? Localizer.T("ui-sum-size", fs.TotalSize / 1073741824.0, fs.Files.Count)
                : Localizer.T("ui-sum-size-unknown");
            return Localizer.T("ui-summary",
                SelectedBuild?.Title ?? "–",
                SelectedLanguage?.DisplayName ?? "–",
                editions.Count > 0 ? string.Join(", ", editions) : "–",
                size,
                Options.Wim2Esd ? "ESD (wimlib, solid)" : "WIM");
        }
    }

    [RelayCommand]
    private Task FetchLatestAsync() => RunBusy(async () =>
    {
        var channel = SelectedChannel?.Channel ?? ReleaseChannel.Retail;
        SelectedPreset = null;
        ShowBuilds(await _api.FetchLatestAsync(channel, Arch));
        StatusMessage = SelectedBuild is null
            ? Localizer.T("ui-status-no-latest", channel.DisplayName(), ArchName)
            : Localizer.T("ui-status-latest", channel.DisplayName(), ArchName, SelectedBuild.Title);
    });

    /// <summary>Freie Suche in der Datenbank (Titel oder Build-Nummer), gefiltert nach Architektur, neueste zuerst.</summary>
    [RelayCommand]
    private Task SearchAsync() => RunBusy(async () =>
    {
        SelectedPreset = null;
        var builds = await _api.ListBuildsAsync(SearchText);
        ShowBuilds(builds
            .Where(b => string.IsNullOrEmpty(b.Arch) || b.Arch.Equals(Arch.ToApiArch(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(b => Version.TryParse(b.Build, out var v) ? v : new Version(0, 0))
            .Take(200));
        StatusMessage = Localizer.T("ui-status-search", Builds.Count, ArchName, SearchText);
    });

    /// <summary>Alle Builds einer Version (z. B. „Windows 11 26H2 Experimental“ → 26340.x), neueste zuerst.</summary>
    [RelayCommand]
    private Task UsePreset(VersionPreset preset) => RunBusy(async () =>
    {
        SelectedPreset = preset;
        SearchText = preset.BuildPrefix;
        ShowBuilds(await _api.ListVersionAsync(preset, Arch));
        StatusMessage = SelectedBuild is null
            ? Localizer.T("ui-status-preset-none", preset.Name, ArchName)
            : Localizer.T("ui-status-preset", Builds.Count, preset.Name, ArchName, SelectedBuild.Build);
    });

    /// <summary>Beim Wechsel der Architektur die gewählte Version gleich neu laden, sonst die Liste leeren.</summary>
    private bool _suppressArchReload;

    partial void OnIsArm64Changed(bool value)
    {
        if (_suppressArchReload)
        {
            return;
        }

        if (SelectedPreset is { } preset)
        {
            _ = UsePresetCommand.ExecuteAsync(preset);
        }
        else
        {
            Builds.Clear();
            SelectedBuild = null;
            StatusMessage = Localizer.T("ui-status-arch", ArchName);
        }
    }

    private Architecture Arch => IsArm64 ? Architecture.Arm64 : Architecture.Amd64;
    private string ArchName => IsArm64 ? "arm64" : "x64";

    private void ShowBuilds(IEnumerable<BuildInfo> builds)
    {
        Builds.Clear();
        foreach (var b in builds)
        {
            Builds.Add(b);
        }

        SelectedBuild = Builds.FirstOrDefault();
    }

    [RelayCommand]
    private Task RefreshFileListAsync() => RunBusy(async () =>
    {
        if (SelectedBuild is null || SelectedLanguage is null)
        {
            StatusMessage = Localizer.T("ui-status-choose-build-lang");
            return;
        }

        var editions = SelectedBaseEditionCodes();
        if (editions.Count == 0)
        {
            StatusMessage = Localizer.T("ui-status-choose-edition");
            return;
        }

        FileSet = await _api.GetFilesAsync(SelectedBuild.Uuid, SelectedLanguage.Code, editions);
        StatusMessage = Localizer.T("ui-status-filelist-updated");
    });

    // ── Build-Start ──────────────────────────────────────────────────
    /// <summary>Arbeitsordner (ohne Leerzeichen). Darin landen UUPs\, Converter und das fertige ISO.</summary>
    [ObservableProperty]
    private string _workDirectory = BuildPlan.DefaultWorkRoot;

    /// <summary>Nur das UUP-Set laden, nicht konvertieren (wie „UUP-Set herunterladen“ auf uupdump.net).</summary>
    [ObservableProperty]
    private bool _downloadOnly;

    /// <summary>Wird ausgelöst, wenn ein gültiger Build gestartet werden soll.</summary>
    public event EventHandler<BuildRequest>? StartBuildRequested;

    /// <summary>Wird ausgelöst, wenn der Build in der Windows-Sandbox laufen soll.</summary>
    public event EventHandler<BuildRequest>? StartSandboxRequested;

    /// <summary>Ordner, in den das ISO am Ende kopiert wird (nur beim Build in der Sandbox gesetzt).</summary>
    public string? OutputDirectory { get; private set; }
    private string? _outputDisplayPath;

    [RelayCommand]
    private void StartBuild()
    {
        if (TryCreateRequest() is { } request)
        {
            StartBuildRequested?.Invoke(this, request);
        }
    }

    [RelayCommand]
    private void StartInSandbox()
    {
        if (TryCreateRequest() is { } request)
        {
            StartSandboxRequested?.Invoke(this, request with { DownloadOnly = false });
        }
    }

    private BuildRequest? TryCreateRequest()
    {
        if (SelectedBuild is null || SelectedLanguage is null)
        {
            StatusMessage = Localizer.T("ui-status-choose-build-lang");
            return null;
        }

        var editions = SelectedBaseEditionCodes();
        if (editions.Count == 0)
        {
            StatusMessage = Localizer.T("ui-status-choose-edition");
            return null;
        }

        if (BuildPlan.ValidateWorkDirectory(WorkDirectory) is { } error)
        {
            StatusMessage = error;
            return null;
        }

        return new BuildRequest(SelectedBuild, SelectedLanguage.Code, editions, BuildOptions(), WorkDirectory, DownloadOnly,
            OutputDirectory, _outputDisplayPath);
    }

    // ── Windows-Sandbox ─────────────────────────────────────────────
    /// <summary>Button „In Windows-Sandbox bauen“ anzeigen (Sandbox installiert, App läuft nicht schon darin).</summary>
    public bool CanUseSandbox { get; } = WindowsSandbox.IsAvailable && !WindowsSandbox.IsInsideSandbox;

    /// <summary>Arbeitsspeicher der Sandbox in MB (Standard 25000 – genug für die ESD-Kompression).</summary>
    [ObservableProperty]
    private double _sandboxMemoryMb = WindowsSandbox.DefaultMemoryMb;

    // ── Microsoft Defender ──────────────────────────────────────────
    private DefenderInfo? _defender;

    /// <summary>Hinweis anzeigen, dass der Echtzeitschutz den Arbeitsordner scannt.</summary>
    [ObservableProperty]
    private bool _showDefenderHint;

    [ObservableProperty]
    private string _defenderHintText = "";

    /// <summary>Defender-Zustand im Hintergrund lesen (WMI kann eine Sekunde dauern).</summary>
    public async Task CheckDefenderAsync()
    {
        if (WindowsSandbox.IsInsideSandbox)
        {
            return;
        }

        _defender = await Task.Run(DefenderStatus.Query);
        UpdateDefenderHint();
    }

    partial void OnWorkDirectoryChanged(string value) => UpdateDefenderHint();

    /// <summary>Windows-Ordnerdialog für den Arbeitsordner; startet im nächsten vorhandenen Ordner des aktuellen Pfads.</summary>
    [RelayCommand]
    private void BrowseWorkDirectory()
    {
        var start = WorkDirectory?.Trim();
        while (!string.IsNullOrEmpty(start) && !Directory.Exists(start))
        {
            start = Path.GetDirectoryName(start);
        }

        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Localizer.T("ui-browse-title"),
            InitialDirectory = string.IsNullOrEmpty(start) ? @"C:\" : start,
        };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return;
        }

        WorkDirectory = dialog.FolderName;
        StatusMessage = BuildPlan.ValidateWorkDirectory(WorkDirectory) ?? Localizer.T("ui-status-workdir", WorkDirectory);
    }

    private void UpdateDefenderHint()
    {
        if (_defender is null || BuildPlan.ValidateWorkDirectory(WorkDirectory) is not null)
        {
            ShowDefenderHint = false;
            return;
        }

        var scans = _defender.Scans(WorkDirectory);
        var folder = DefenderStatus.SuggestedExclusion(WorkDirectory);
        ShowDefenderHint = scans != false;
        DefenderHintText = Localizer.T(scans == true ? "ui-defender-scans" : "ui-defender-unknown", folder)
                           + Localizer.T("ui-defender-advice");
    }

    [RelayCommand]
    private void CopyDefenderCommand()
    {
        var command = DefenderStatus.ExclusionCommand(DefenderStatus.SuggestedExclusion(WorkDirectory));
        try
        {
            Clipboard.SetText(command);
            StatusMessage = Localizer.T("ui-status-copied", command);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            StatusMessage = Localizer.T("ui-status-clipboard-busy", command);
        }
    }

    /// <summary>Zuletzt angehängter Build-Unterordner (wird beim nächsten Build ersetzt statt verschachtelt).</summary>
    private string? _workFolderName;

    /// <summary>Build-Unterordner an den gewählten Basisordner hängen; ein selbst gewählter Ordner bleibt erhalten.</summary>
    private void SuggestWorkDirectory()
    {
        if (SelectedBuild is null)
        {
            return;
        }

        var name = BuildPlan.WorkFolderName(SelectedBuild.Build, SelectedBuild.Arch, SelectedLanguage?.Code);
        WorkDirectory = BuildPlan.SuggestWorkDirectory(WorkDirectory, _workFolderName, name);
        _workFolderName = name;
    }

    // ── Auswahl sichern/wiederherstellen (für den Neustart mit Administratorrechten) ──
    private SelectionState? _restore;
    private TaskCompletionSource? _restoreDone;

    /// <summary>Momentaufnahme der Auswahl. Null, solange kein Build gewählt ist.</summary>
    public SelectionState? CaptureState(bool autoStartBuild) => SelectedBuild is null ? null : new SelectionState
    {
        Build = SelectedBuild,
        Language = SelectedLanguage?.Code,
        Editions = SelectedBaseEditionCodes().ToList(),
        VirtualEditions = VirtualEditionItems.Where(v => v.IsSelected).Select(v => v.Code).ToList(),
        Options = Options,
        WorkDirectory = WorkDirectory,
        DownloadOnly = DownloadOnly,
        IsArm64 = IsArm64,
        AutoStartBuild = autoStartBuild,
        OutputDirectory = OutputDirectory,
        OutputDisplayPath = _outputDisplayPath,
    };

    /// <summary>
    /// Stellt eine gesicherte Auswahl wieder her und wartet, bis Sprachen und Editionen geladen sind.
    /// Gibt true zurück, wenn Build, Sprache und mindestens eine Edition wiederhergestellt sind.
    /// </summary>
    public async Task<bool> RestoreAsync(SelectionState state)
    {
        _restore = state;
        _lastError = null;
        _restoreDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _suppressArchReload = true; // OnIsArm64Changed würde sonst die Liste leeren
        IsArm64 = state.IsArm64;
        _suppressArchReload = false;
        Options = state.Options;
        Builds.Clear();
        Builds.Add(state.Build);
        SelectedBuild = state.Build;

        // Sprachen/Editionen kommen aus der API (mit Wiederholungen bei Rate-Limit); höchstens 90 s warten.
        var finished = await Task.WhenAny(_restoreDone.Task, Task.Delay(TimeSpan.FromSeconds(90))) == _restoreDone.Task;
        _restore = null;
        var complete = finished && SelectedLanguage is not null && SelectedBaseEditionCodes().Count > 0;
        StatusMessage = complete
            ? Localizer.T("ui-status-restored")
            : Localizer.T("ui-status-restored-partial", _lastError is { } m ? $" ({m})" : "");
        return complete;
    }

    private void FinishRestore()
    {
        if (_restore is not { } state)
        {
            return;
        }

        var wanted = state.VirtualEditions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var v in VirtualEditionItems.Where(v => v.IsAvailable))
        {
            v.IsSelected = wanted.Contains(v.Code);
        }

        WorkDirectory = state.WorkDirectory;
        _workFolderName = SelectedBuild is { } b ? BuildPlan.WorkFolderName(b.Build, b.Arch, SelectedLanguage?.Code) : null;
        DownloadOnly = state.DownloadOnly;
        OutputDirectory = state.OutputDirectory;
        _outputDisplayPath = state.OutputDisplayPath;
        _restore = null;
        _restoreDone?.TrySetResult();
    }

    public IReadOnlyList<string> SelectedBaseEditionCodes() =>
        EditionItems.Where(e => e.IsSelected).Select(e => e.Code).ToList();

    /// <summary>Überträgt die Auswahl der virtuellen Editionen in die Converter-Optionen.</summary>
    public ConvertOptions BuildOptions()
    {
        Options.VirtualEditions = VirtualEditionItems.Where(v => v.IsSelected).Select(v => v.Code).ToList();
        Options.CreateVirtualEditions = Options.VirtualEditions.Count > 0;
        if (!LcuWinReSupported)
        {
            Options.LcuWinRE = false; // ausgeblendet: ein früher gesetztes Häkchen nicht unsichtbar mitschleppen
        }
        return Options;
    }

    /// <summary>„LCU auch in WinRE“ wirkt nur bis Build 26051 – danach setzt der Converter die Option selbst zurück.</summary>
    public bool LcuWinReSupported =>
        ConverterStep.MajorBuild(SelectedBuild?.Build) is not { } b || b <= ConverterStep.LcuWinReLastSupportedBuild;

    public string LcuWinReToolTip => LcuWinReSupported
        ? Localizer.T("ui-opt-lcu-winre-tip")
        : Localizer.T("ui-opt-lcu-winre-unavailable", SelectedBuild?.Build);

    partial void OnSelectedBuildChanged(BuildInfo? value)
    {
        OnPropertyChanged(nameof(LcuWinReSupported));
        OnPropertyChanged(nameof(LcuWinReToolTip));
        Languages.Clear();
        EditionItems.Clear();
        FileSet = null;
        if (value is not null)
        {
            _ = RunBusy(async () =>
            {
                foreach (var l in await _api.ListLanguagesAsync(value.Uuid))
                {
                    Languages.Add(l);
                }

                var preferred = _restore?.Language ?? "de-de";
                SelectedLanguage = Languages.FirstOrDefault(l => l.Code == preferred) ?? Languages.FirstOrDefault();
            });
        }
    }

    partial void OnSelectedLanguageChanged(LanguageInfo? value)
    {
        SuggestWorkDirectory();
        foreach (var e in EditionItems)
        {
            e.PropertyChanged -= OnEditionChanged;
        }

        EditionItems.Clear();
        FileSet = null;
        if (value is null || SelectedBuild is null)
        {
            UpdateVirtualAvailability();
            return;
        }

        _ = RunBusy(async () =>
        {
            var wanted = _restore?.Editions.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? ["PROFESSIONAL"];
            foreach (var e in await _api.ListEditionsAsync(SelectedBuild.Uuid, value.Code))
            {
                var item = new SelectableItem(e.Code, e.DisplayName) { IsSelected = wanted.Contains(e.Code) };
                item.PropertyChanged += OnEditionChanged;
                EditionItems.Add(item);
            }

            UpdateVirtualAvailability();
            FinishRestore();
            OnPropertyChanged(nameof(Summary));
        });
    }

    private void OnEditionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectableItem.IsSelected))
        {
            FileSet = null;
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Wählt eine virtuelle Edition, wird die nötige Basis-Edition automatisch mitgewählt.</summary>
    private void OnVirtualEditionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SelectableItem.IsSelected) || sender is not SelectableItem v)
        {
            return;
        }

        if (v.IsSelected)
        {
            var baseItem = EditionItems.FirstOrDefault(x => x.Code.Equals(v.Requires, StringComparison.OrdinalIgnoreCase));
            if (baseItem is not null)
            {
                baseItem.IsSelected = true;
            }
        }

        OnPropertyChanged(nameof(Summary));
    }

    private void UpdateVirtualAvailability()
    {
        var available = EditionItems.Select(e => e.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var v in VirtualEditionItems)
        {
            v.IsAvailable = v.Requires is not null && available.Contains(v.Requires);
            if (!v.IsAvailable)
            {
                v.IsSelected = false;
            }
        }
    }

    /// <summary>Letzte Fehlermeldung aus <see cref="RunBusy"/> (für die Meldung nach einer Wiederherstellung).</summary>
    private string? _lastError;

    private async Task RunBusy(Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _lastError = Localizer.T("ui-error", ex.Message);
            StatusMessage = _lastError;
            _restoreDone?.TrySetResult(); // laufende Wiederherstellung nicht hängen lassen
        }
        finally
        {
            IsBusy = false;
        }
    }
}
