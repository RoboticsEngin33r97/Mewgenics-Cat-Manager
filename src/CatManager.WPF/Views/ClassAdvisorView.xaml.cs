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

    private void OnPairDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ClassAdvisorViewModel vm && PairGrid.SelectedItem is ClassPairRow row)
        {
            vm.OpenInPlannerCommand.Execute(row);
        }
    }
}
