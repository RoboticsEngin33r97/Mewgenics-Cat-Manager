using System.Windows.Controls;
using System.Windows.Input;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class PairRankingView : UserControl
{
    public PairRankingView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PairRankingViewModel vm && Grid.SelectedItem is PairRow row)
        {
            vm.OpenInPlannerCommand.Execute(row);
        }
    }
}
