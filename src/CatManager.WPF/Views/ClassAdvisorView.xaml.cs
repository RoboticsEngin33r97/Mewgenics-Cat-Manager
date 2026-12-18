using System.Windows.Controls;
using System.Windows.Input;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class ClassAdvisorView : UserControl
{
    public ClassAdvisorView() => InitializeComponent();

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer sv && !e.Handled)
        {
            sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta / 3.0);
            e.Handled = true;
        }
    }

    private void OnFitDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ClassAdvisorViewModel vm && FitGrid.SelectedItem is ClassFitRow row)
        {
            vm.PickClassCommand.Execute(row);
        }
    }

    private void OnPairDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ClassAdvisorViewModel vm && sender is DataGrid { SelectedItem: ClassPairRow row })
        {
            vm.OpenInPlannerCommand.Execute(row);
        }
    }
}
