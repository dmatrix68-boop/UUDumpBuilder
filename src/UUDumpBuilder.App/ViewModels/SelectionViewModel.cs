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
        new(ReleaseChannel.Retail, "Public Release", "Aktueller Build für normale Nutzer"),
        new(ReleaseChannel.ReleasePreview, "Release Preview", "Zuverlässige Vorschau der nächsten Version"),
        new(ReleaseChannel.Beta, "Beta Channel", "Neue Funktionen, für Early Adopter"),
        new(ReleaseChannel.Dev, "Experimental Channel", "Weniger stabil, für Enthusiasten"),
        new(ReleaseChannel.Canary, "Future Platforms", "Instabil, Plattformänderungen"),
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
            var size = FileSet is { } fs ? $"{fs.TotalSize / 1073741824.0:N2} GiB ({fs.Files.Count} Dateien)" : "– (Dateiliste noch nicht abgefragt)";
            return $"Build:     {SelectedBuild?.Title ?? "–"}\n" +
                   $"Sprache:   {SelectedLanguage?.DisplayName ?? "–"}\n" +
                   $"Editionen: {(editions.Count > 0 ? string.Join(", ", editions) : "–")}\n" +
                   $"Download:  {size}\n" +
                   $"Format:    {(Options.Wim2Esd ? "ESD (wimlib, solid)" : "WIM")}";
        }
    }

    [RelayCommand]
    private Task FetchLatestAsync() => RunBusy(async () =>
    {
        var channel = SelectedChannel?.Channel ?? ReleaseChannel.Retail;
        SelectedPreset = null;
        ShowBuilds(await _api.FetchLatestAsync(channel, Arch));
        StatusMessage = SelectedBuild is null
            ? $"Kein {channel.DisplayName()}-Build für {ArchName} gefunden."
            : $"Neuester {channel.DisplayName()}-Build ({ArchName}): {SelectedBuild.Title}";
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
        StatusMessage = $"{Builds.Count} Builds ({ArchName}) für „{SearchText}“.";
    });

    /// <summary>Alle Builds einer Version (z. B. „Windows 11 26H2 Experimental“ → 26340.x), neueste zuerst.</summary>
    [RelayCommand]
    private Task UsePreset(VersionPreset preset) => RunBusy(async () =>
    {
        SelectedPreset = preset;
        SearchText = preset.BuildPrefix;
        ShowBuilds(await _api.ListVersionAsync(preset, Arch));
        StatusMessage = SelectedBuild is null
            ? $"Keine Builds für {preset.Name} ({ArchName}) gefunden."
            : $"{Builds.Count} Builds für {preset.Name} ({ArchName}), neuester: {SelectedBuild.Build}";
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
            StatusMessage = $"Architektur {ArchName} gewählt – bitte Build neu holen oder suchen.";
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
            StatusMessage = "Bitte zuerst Build und Sprache wählen.";
            return;
        }

        var editions = SelectedBaseEditionCodes();
        if (editions.Count == 0)
        {
            StatusMessage = "Bitte mindestens eine Edition wählen.";
            return;
        }

        FileSet = await _api.GetFilesAsync(SelectedBuild.Uuid, SelectedLanguage.Code, editions);
        StatusMessage = "Dateiliste aktualisiert.";
    });

    // ── Build-Start ──────────────────────────────────────────────────
    /// <summary>Arbeitsordner (ohne Leerzeichen). Darin landen UUPs\, Converter und das fertige ISO.</summary>
    [ObservableProperty]
    private string _workDirectory = @"C:\UUDumpBuilder";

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
            StatusMessage = "Bitte zuerst Build und Sprache wählen.";
            return null;
        }

        var editions = SelectedBaseEditionCodes();
        if (editions.Count == 0)
        {
            StatusMessage = "Bitte mindestens eine Edition wählen.";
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
            Title = "Arbeitsordner wählen (Pfad ohne Leerzeichen)",
            InitialDirectory = string.IsNullOrEmpty(start) ? @"C:\" : start,
        };
        if (dialog.ShowDialog(Application.Current?.MainWindow) != true)
        {
            return;
        }

        WorkDirectory = dialog.FolderName;
        StatusMessage = BuildPlan.ValidateWorkDirectory(WorkDirectory) ?? $"Arbeitsordner: {WorkDirectory}";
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
        DefenderHintText = (scans == true
                               ? $"Der Echtzeitschutz prüft jede Datei in {folder}."
                               : $"Echtzeitschutz aktiv – ob {folder} ausgenommen ist, lässt sich ohne Adminrechte nicht prüfen.")
                           + " Eine Ausnahme kann den Build deutlich beschleunigen; Dateien darin werden dann nicht mehr gescannt. "
                           + "Befehl in einer PowerShell als Administrator ausführen – oder in der Sandbox bauen.";
    }

    [RelayCommand]
    private void CopyDefenderCommand()
    {
        var command = DefenderStatus.ExclusionCommand(DefenderStatus.SuggestedExclusion(WorkDirectory));
        try
        {
            Clipboard.SetText(command);
            StatusMessage = $"Kopiert: {command}";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            StatusMessage = $"Zwischenablage belegt – Befehl: {command}";
        }
    }

    private void SuggestWorkDirectory()
    {
        if (SelectedBuild is null)
        {
            return;
        }

        var lang = SelectedLanguage?.Code ?? "xx-xx";
        var name = $"{SelectedBuild.Build}_{SelectedBuild.Arch}_{lang}";
        WorkDirectory = Path.Combine(@"C:\UUDumpBuilder", string.Concat(name.Split(Path.GetInvalidFileNameChars())).Replace(' ', '_'));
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
            ? "Auswahl nach dem Neustart wiederhergestellt."
            : $"Auswahl nur teilweise wiederhergestellt{(StatusMessage is { } m && m.StartsWith("Fehler") ? $" ({m})" : "")} – bitte prüfen und den Build erneut starten.";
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
        ? "Integriert das kumulative Update (LCU) zusätzlich in winre.wim (nur bis Build 26051)."
        : $"Bei Build {SelectedBuild?.Build} nicht verfügbar: Der Converter integriert das LCU ab Build 26052 nur in boot.wim; WinRE erhält das SafeOS-Update.";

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

    private async Task RunBusy(Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Fehler: {ex.Message}";
            _restoreDone?.TrySetResult(); // laufende Wiederherstellung nicht hängen lassen
        }
        finally
        {
            IsBusy = false;
        }
    }
}
