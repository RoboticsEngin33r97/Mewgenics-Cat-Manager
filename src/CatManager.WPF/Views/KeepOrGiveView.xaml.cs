using System.Windows.Controls;
using System.Windows.Input;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class KeepOrGiveView : UserControl
{
    public KeepOrGiveView() => InitializeComponent();

    private void OnCatDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is KeepOrGiveViewModel vm && CatGrid.SelectedItem is KeepRow row)
        {
            vm.OpenDetailsCommand.Execute(row);
        }
    }
}
