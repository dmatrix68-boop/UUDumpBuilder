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

    /// <summary>Klick auf den bereits markierten Schritt hebt die Markierung (und damit den Log-Filter) auf.</summary>
    private void StepItem_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { IsSelected: true } item)
        {
            item.IsSelected = false;
            e.Handled = true;
        }
    }

    private void StepList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && sender is ListBox list)
        {
            list.SelectedItem = null;
            e.Handled = true;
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
