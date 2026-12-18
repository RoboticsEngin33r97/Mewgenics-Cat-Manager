using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CatManager.WPF.Controls;

/// <summary>
/// Two fixes that make every row of a drop-down list take its click:
/// <list type="bullet">
/// <item>The Fluent theme draws a row without a background, so only its text and icon could be clicked; a click beside
/// the text fell through to the list and did nothing. Each row gets a transparent background across its width.</item>
/// <item>No tooltip opens while a drop-down list is open: neither the list's own tooltip nor the larger picture of an
/// icon in its rows (a class collar in the class list). Both open at the mouse, on top of the rows below it, and caught
/// the click meant for those rows.</item>
/// </list>
/// </summary>
public static class DropDownFixes
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        // ToolTipOpening is raised directly on the element that owns the tooltip, so listen on every element.
        EventManager.RegisterClassHandler(typeof(FrameworkElement), ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler(OnToolTipOpening));
    }

    /// <summary>
    /// Set on every row by the app's ComboBoxItem style (Themes/Shared.xaml). A class handler for Loaded is not enough:
    /// WPF only raises Loaded on elements that listen to it themselves.
    /// </summary>
    public static readonly DependencyProperty ClickableRowProperty = DependencyProperty.RegisterAttached(
        "ClickableRow", typeof(bool), typeof(DropDownFixes), new PropertyMetadata(false, OnClickableRowChanged));

    public static bool GetClickableRow(DependencyObject d) => (bool)(d ?? throw new ArgumentNullException(nameof(d))).GetValue(ClickableRowProperty);

    public static void SetClickableRow(DependencyObject d, bool value) => (d ?? throw new ArgumentNullException(nameof(d))).SetValue(ClickableRowProperty, value);

    private static void OnClickableRowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ComboBoxItem item && e.NewValue is true)
        {
            item.Loaded += OnItemLoaded;
        }
    }

    /// <summary>Gives the row's outer panel a transparent background when the theme leaves it without one.</summary>
    public static void MakeClickable(ComboBoxItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (VisualTreeHelper.GetChildrenCount(item) > 0 && VisualTreeHelper.GetChild(item, 0) is Panel { Background: null } root)
        {
            root.Background = Brushes.Transparent;
        }
    }

    /// <summary>True when the element is an open drop-down list or sits inside one (its rows are in a popup).</summary>
    public static bool InOpenDropDown(DependencyObject element)
    {
        for (var d = element; d is not null; d = Parent(d))
        {
            if (d is ComboBox { IsDropDownOpen: true })
            {
                return true;
            }
        }

        return false;
    }

    // A popup's content has no visual parent outside the popup; the popup itself leads back to its ComboBox.
    private static DependencyObject? Parent(DependencyObject d) =>
        (d as FrameworkElement)?.Parent as System.Windows.Controls.Primitives.Popup
        ?? (d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : null)
        ?? LogicalTreeHelper.GetParent(d)
        ?? (d as FrameworkElement)?.TemplatedParent;

    private static void OnItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ComboBoxItem item)
        {
            MakeClickable(item);
        }
    }

    private static void OnToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is DependencyObject d && InOpenDropDown(d))
        {
            e.Handled = true;
        }
    }
}
