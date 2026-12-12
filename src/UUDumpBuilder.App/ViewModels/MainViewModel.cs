using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UUDumpBuilder.Core.Api;
using UUDumpBuilder.Core.Pipeline;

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

    /// <summary>0 = Auswahl, 1 = Build, 2 = Über.</summary>
    [ObservableProperty]
    private int _pageIndex;

    [RelayCommand]
    private void ShowSelection() => PageIndex = 0;

    [RelayCommand]
    private void ShowBuild() => PageIndex = 1;

    [RelayCommand]
    private void ShowAbout() => PageIndex = 2;

    private async void OnStartBuildRequested(object? sender, BuildRequest request)
    {
        if (Build.IsRunning)
        {
            Selection.StatusMessage = "Es läuft bereits ein Build.";
            return;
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
}
