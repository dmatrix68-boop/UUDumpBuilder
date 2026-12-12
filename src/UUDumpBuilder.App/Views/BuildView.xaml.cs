using System.Windows;
using System.Windows.Controls;
using UUDumpBuilder.App.ViewModels;

namespace UUDumpBuilder.App.Views;

public partial class BuildView : UserControl
{
    public BuildView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is BuildViewModel oldVm)
        {
            oldVm.LogAppended -= OnLogAppended;
        }

        if (e.NewValue is BuildViewModel vm)
        {
            vm.LogAppended += OnLogAppended;
        }
    }

    private void OnLogAppended(object? sender, EventArgs e)
    {
        if (DataContext is BuildViewModel { AutoScroll: true } && LogList.Items.Count > 0)
        {
            LogList.ScrollIntoView(LogList.Items[^1]);
        }
    }
}
