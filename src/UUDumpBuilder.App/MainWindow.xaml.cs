using UUDumpBuilder.App.ViewModels;
using Wpf.Ui.Controls;

namespace UUDumpBuilder.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        Services.WindowPlacement.Attach(this);
    }
}
