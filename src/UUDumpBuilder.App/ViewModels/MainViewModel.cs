using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace UUDumpBuilder.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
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
}
