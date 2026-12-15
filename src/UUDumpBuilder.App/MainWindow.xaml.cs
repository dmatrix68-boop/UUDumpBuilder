using UUDumpBuilder.App.ViewModels;
using Wpf.Ui.Controls;

namespace UUDumpBuilder.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        var vm = new MainViewModel();
        DataContext = vm;
        Services.WindowPlacement.Attach(this);
        if (Services.AdminRestart.IsAdministrator)
        {
            Title += " (Administrator)";
        }

        Loaded += async (_, _) =>
        {
            // Bei „Systemstandard“ jetzt auch auf Wechsel in Windows hören (braucht das geladene Fenster).
            Services.AppTheme.Apply(vm.UiTheme, this);
            await vm.RestorePendingAsync();
        };
    }
}
