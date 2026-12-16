using System.Windows.Controls;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class MainWindow
{
    public MainWindow() => InitializeComponent();

    private void OnSavePicked(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainViewModel vm && SavePicker.SelectedItem is SaveChoice choice)
        {
            vm.OpenDiscoveredCommand.Execute(choice);
            SavePicker.SelectedItem = null;
        }
    }
}
