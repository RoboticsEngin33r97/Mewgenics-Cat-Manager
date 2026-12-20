using System.Windows;
using System.Windows.Controls;

namespace CatManager.WPF.Views;

public partial class TeamBuilderView : UserControl
{
    public TeamBuilderView() => InitializeComponent();

    /// <summary>The top alert's button: scrolls the House Boss section to the top of the view.</summary>
    private void GoToHouseBoss(object sender, RoutedEventArgs e)
    {
        if (Scroller.Content is UIElement content)
        {
            var y = HouseBossSection.TranslatePoint(new Point(0, 0), content).Y;
            Scroller.ScrollToVerticalOffset(Math.Max(0, y - 4));
        }
    }
}
