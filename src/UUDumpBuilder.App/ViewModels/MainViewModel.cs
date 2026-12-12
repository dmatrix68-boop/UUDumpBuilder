using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UUDumpBuilder.App.Services;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Pipeline;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace UUDumpBuilder.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly UupDumpClient _api = new();

    public MainViewModel()
    {
        Selection.StartBuildRequested += OnStartBuildRequested;
    }

    public SelectionViewModel Selection { get; } = new();
    public BuildViewModel Build { get; } = new();

    /// <summary>Läuft die App mit Administratorrechten? (Für die Konvertierung nötig.)</summary>
    public bool IsAdmin => AdminRestart.IsAdministrator;

    /// <summary>0 = Auswahl, 1 = Build, 2 = Über.</summary>
    [ObservableProperty]
    private int _pageIndex;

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
                "Build läuft",
                "Ein Build läuft gerade. Beim Neustart wird er abgebrochen; bereits geladene Dateien bleiben erhalten und werden beim nächsten Start weiterverwendet.",
                "Trotzdem neu starten"))
        {
            return;
        }

        Restart(autoStartBuild: false);
    }

    /// <summary>Nach dem Start aufrufen: übernimmt eine beim Neustart übergebene Auswahl und startet ggf. den Build.</summary>
    public async Task RestorePendingAsync()
    {
        if (AdminRestart.TakePendingState() is not { } state)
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
            Selection.StatusMessage = "Es läuft bereits ein Build.";
            return;
        }

        if (!request.DownloadOnly && !IsAdmin)
        {
            var box = new MessageBox
            {
                Title = "Administratorrechte nötig",
                Content = "Für die Konvertierung zum ISO braucht UUDumpBuilder Administratorrechte (DISM, Image-Mounts).\n\n" +
                          "Jetzt als Administrator neu starten? Die Auswahl wird übernommen und der Build startet danach automatisch.",
                PrimaryButtonText = "Als Administrator neu starten",
                SecondaryButtonText = "Nur herunterladen",
                CloseButtonText = "Abbrechen",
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
            Build.StatusText = $"Fehler: {ex.Message}";
        }
    }

    private void Restart(bool autoStartBuild)
    {
        if (!AdminRestart.TryRestartElevated(Selection.CaptureState(autoStartBuild), out var error))
        {
            Selection.StatusMessage = error;
            Build.StatusText = error ?? Build.StatusText;
        }
    }

    private static async Task<bool> ConfirmAsync(string title, string text, string yes)
    {
        var box = new MessageBox { Title = title, Content = text, PrimaryButtonText = yes, CloseButtonText = "Abbrechen" };
        return await box.ShowDialogAsync() == MessageBoxResult.Primary;
    }
}
