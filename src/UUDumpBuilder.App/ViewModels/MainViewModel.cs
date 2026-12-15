using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UUDumpBuilder.App.Services;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Pipeline;
using UUDumpBuilder.Core.Text;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace UUDumpBuilder.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly UupDumpClient _api = new();

    public MainViewModel()
    {
        Selection.StartBuildRequested += OnStartBuildRequested;
        Selection.StartSandboxRequested += OnStartSandboxRequested;
    }

    /// <summary>Läuft die App in der Windows-Sandbox?</summary>
    public bool IsInSandbox => Core.Sandbox.WindowsSandbox.IsInsideSandbox;

    public SelectionViewModel Selection { get; } = new();
    public BuildViewModel Build { get; } = new();

    /// <summary>Läuft die App mit Administratorrechten? (Für die Konvertierung nötig.)</summary>
    public bool IsAdmin => AdminRestart.IsAdministrator;

    /// <summary>0 = Auswahl, 1 = Build, 2 = Über.</summary>
    [ObservableProperty]
    private int _pageIndex;

    // ── Sprache der Oberfläche ──────────────────────────────────────
    public sealed record LanguageOption(string Code, string Name);

    /// <summary>Sprachen der Oberfläche, jeweils in der eigenen Sprache benannt.</summary>
    public IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new(Localizer.German, "Deutsch"),
        new(Localizer.English, "English"),
    ];

    /// <summary>Gewählte Sprache. Ein Wechsel wird gespeichert und gilt nach einem Neustart.</summary>
    [ObservableProperty]
    private string _uiLanguage = Localizer.Language;

    partial void OnUiLanguageChanged(string value)
    {
        if (Localizer.Normalize(value) is not { } lang)
        {
            return;
        }

        (UiSettings.Load() with { Language = lang }).Save();
        if (lang != Localizer.Language)
        {
            _ = OfferLanguageRestartAsync(lang);
        }
    }

    // ── Farbschema ──────────────────────────────────────────────────
    public sealed record ThemeOption(string Code, string Name);

    /// <summary>Farbschemata der Oberfläche (Systemstandard, Hell, Dunkel).</summary>
    public IReadOnlyList<ThemeOption> Themes { get; } =
    [
        new(AppTheme.SystemDefault, Localizer.T("ui-theme-system")),
        new(AppTheme.Light, Localizer.T("ui-theme-light")),
        new(AppTheme.Dark, Localizer.T("ui-theme-dark")),
    ];

    /// <summary>Gewähltes Farbschema. Ein Wechsel wird gespeichert und gilt sofort.</summary>
    [ObservableProperty]
    private string _uiTheme = AppTheme.Normalize(UiSettings.Load().Theme);

    partial void OnUiThemeChanged(string value)
    {
        var theme = AppTheme.Normalize(value);
        (UiSettings.Load() with { Theme = theme }).Save();
        AppTheme.Apply(theme, System.Windows.Application.Current.MainWindow);
    }

    /// <summary>Fragt in der neuen Sprache, ob jetzt neu gestartet werden soll; die Auswahl wird übernommen.</summary>
    private async Task OfferLanguageRestartAsync(string lang)
    {
        var text = Localizer.Get(lang, "ui-language-text");
        if (Build.IsRunning)
        {
            text += "\n\n" + Localizer.Get(lang, "ui-language-text-running");
        }

        var box = new MessageBox
        {
            Title = Localizer.Get(lang, "ui-language-title"),
            Content = text,
            PrimaryButtonText = Localizer.Get(lang, "ui-language-restart"),
            CloseButtonText = Localizer.Get(lang, "ui-language-later"),
        };
        if (await box.ShowDialogAsync() != MessageBoxResult.Primary)
        {
            Selection.StatusMessage = Localizer.Get(lang, "ui-language-saved");
            return;
        }

        if (!AdminRestart.TryRestart(Selection.CaptureState(autoStartBuild: false), elevate: false, lang, out var error))
        {
            Selection.StatusMessage = error;
        }
    }

    [RelayCommand]
    private void ShowSelection() => PageIndex = 0;

    [RelayCommand]
    private void ShowBuild() => PageIndex = 1;

    [RelayCommand]
    private void ShowAbout() => PageIndex = 2;

    /// <summary>Neustart mit Administratorrechten; die aktuelle Auswahl wird mitgenommen.</summary>
    [RelayCommand]
    private async Task RestartAsAdminAsync()
    {
        if (Build.IsRunning && !await ConfirmAsync(
                Localizer.T("ui-build-running-title"),
                Localizer.T("ui-build-running-text"),
                Localizer.T("ui-restart-anyway")))
        {
            return;
        }

        Restart(autoStartBuild: false);
    }

    /// <summary>Nach dem Start aufrufen: übernimmt eine beim Neustart übergebene Auswahl und startet ggf. den Build.</summary>
    public async Task RestorePendingAsync()
    {
        _ = Selection.CheckDefenderAsync();
        if ((SandboxBuild.TakeState() ?? AdminRestart.TakePendingState()) is not { } state)
        {
            return;
        }

        var complete = await Selection.RestoreAsync(state);
        if (state.AutoStartBuild && complete && (IsAdmin || state.DownloadOnly))
        {
            Selection.StartBuildCommand.Execute(null);
        }
    }

    private async void OnStartBuildRequested(object? sender, BuildRequest request)
    {
        if (Build.IsRunning)
        {
            Selection.StatusMessage = Localizer.T("ui-status-already-running");
            return;
        }

        if (!request.DownloadOnly && !IsAdmin)
        {
            var box = new MessageBox
            {
                Title = Localizer.T("ui-admin-needed-title"),
                Content = Localizer.T("ui-admin-needed-text"),
                PrimaryButtonText = Localizer.T("ui-admin-needed-restart"),
                SecondaryButtonText = Localizer.T("ui-admin-needed-download"),
                CloseButtonText = Localizer.T("ui-cancel"),
            };
            switch (await box.ShowDialogAsync())
            {
                case MessageBoxResult.Primary:
                    Restart(autoStartBuild: true);
                    return;
                case MessageBoxResult.Secondary:
                    request = request with { DownloadOnly = true };
                    break;
                default:
                    return;
            }
        }

        PageIndex = 1;
        try
        {
            await Build.RunAsync(BuildPlan.Create(request, _api), request.WorkDirectory);
        }
        catch (Exception ex)
        {
            Build.StatusText = Localizer.T("ui-error", ex.Message);
        }
    }

    private async void OnStartSandboxRequested(object? sender, BuildRequest request)
    {
        if (!await ConfirmAsync(
                Localizer.T("ui-sum-sandbox"),
                Localizer.T("ui-sandbox-confirm-text", Selection.SandboxMemoryMb, request.WorkDirectory),
                Localizer.T("ui-sandbox-confirm-start")))
        {
            return;
        }

        if (Selection.CaptureState(autoStartBuild: true) is not { } state)
        {
            return;
        }

        Selection.StatusMessage = SandboxBuild.TryLaunch(state, request.WorkDirectory, (int)Selection.SandboxMemoryMb, out var error)
            ? Localizer.T("ui-status-sandbox-started", request.WorkDirectory)
            : error;
    }

    private void Restart(bool autoStartBuild)
    {
        if (!AdminRestart.TryRestart(Selection.CaptureState(autoStartBuild), elevate: true, Localizer.Language, out var error))
        {
            Selection.StatusMessage = error;
            Build.StatusText = error ?? Build.StatusText;
        }
    }

    private static async Task<bool> ConfirmAsync(string title, string text, string yes)
    {
        var box = new MessageBox { Title = title, Content = text, PrimaryButtonText = yes, CloseButtonText = Localizer.T("ui-cancel") };
        return await box.ShowDialogAsync() == MessageBoxResult.Primary;
    }
}
