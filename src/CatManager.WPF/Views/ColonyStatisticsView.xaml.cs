using System.Windows.Controls;
using System.Windows.Input;

namespace CatManager.WPF.Views;

public partial class ColonyStatisticsView : UserControl
{
    public ColonyStatisticsView() => InitializeComponent();

    // Charts and cards do not scroll themselves; pass the wheel to the tab's scroll viewer.
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer sv && !e.Handled)
        {
            sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta / 3.0);
            e.Handled = true;
        }
    }
}
