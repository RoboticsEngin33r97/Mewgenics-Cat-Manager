using System.Windows.Controls;
using System.Windows.Input;

namespace CatManager.WPF.Views;

public partial class BreedingPlannerView : UserControl
{
    public BreedingPlannerView() => InitializeComponent();

    // The grids do not scroll themselves; pass the wheel to the page so it scrolls over a grid too.
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer sv && !e.Handled)
        {
            sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta / 3.0);
            e.Handled = true;
        }
    }
}
