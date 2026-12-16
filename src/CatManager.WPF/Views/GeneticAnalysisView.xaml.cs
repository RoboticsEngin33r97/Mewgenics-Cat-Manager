using System.Windows.Controls;
using System.Windows.Input;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class GeneticAnalysisView : UserControl
{
    public GeneticAnalysisView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is GeneticAnalysisViewModel vm && Grid.SelectedItem is InbreedingRow row)
        {
            vm.ShowTreeCommand.Execute(row);
        }
    }
}
