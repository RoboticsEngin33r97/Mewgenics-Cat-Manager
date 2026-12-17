using System.Windows;
using System.Windows.Controls;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class PhotoStudioView : UserControl
{
    public PhotoStudioView()
    {
        InitializeComponent();
    }

    private void OnPortraitChecked(object sender, RoutedEventArgs e)
    {
        if (DataContext is PhotoStudioViewModel vm)
        {
            vm.IsGroup = false;
        }
    }
}
