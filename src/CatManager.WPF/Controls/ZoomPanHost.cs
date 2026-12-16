using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CatManager.WPF.Controls;

/// <summary>
/// Shows one large child with mouse-wheel zoom (around the pointer), drag to pan (left button on empty space,
/// or middle button anywhere) and keyboard (+, -, 0 = fit, arrows). The child is laid out at its desired size.
/// </summary>
public sealed class ZoomPanHost : Decorator
{
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(ZoomPanHost),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsArrange, null, (_, v) => Math.Clamp((double)v, MinZoom, MaxZoom)));

    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _translate = new();
    private bool _fitPending = true;
    private Point? _dragStart;
    private Vector _dragOrigin;

    public ZoomPanHost()
    {
        ClipToBounds = true;
        Focusable = true;
        Background = Brushes.Transparent;
        FocusVisualStyle = null;
    }

    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public Brush Background { get; set; }

    public const double MinZoom = 0.05;
    public const double MaxZoom = 3.0;


    protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
    {
        base.OnVisualChildrenChanged(visualAdded, visualRemoved);
        if (visualAdded is UIElement e)
        {
            e.RenderTransform = new TransformGroup { Children = { _scale, _translate } };
            e.RenderTransformOrigin = new Point(0, 0);
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        Child?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(double.IsInfinity(constraint.Width) ? 0 : constraint.Width, double.IsInfinity(constraint.Height) ? 0 : constraint.Height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(Child.DesiredSize));
        _scale.ScaleX = _scale.ScaleY = Zoom;
        if (_fitPending && Child is { DesiredSize.Width: > 0 } && arrangeSize.Width > 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, Fit);
        }

        return arrangeSize;
    }

    protected override void OnRender(DrawingContext drawingContext) => drawingContext.DrawRectangle(Background, null, new Rect(RenderSize));

    /// <summary>Fit after the next layout pass, when the child has its new size.</summary>
    public void RequestFit()
    {
        _fitPending = true;
        InvalidateMeasure();
        InvalidateArrange();
    }

    /// <summary>Zoom so the whole child fits, centred.</summary>
    public void Fit()
    {
        if (Child is null || ActualWidth <= 0 || Child.DesiredSize.Width <= 0)
        {
            _fitPending = true; // not laid out yet: fit as soon as it is
            return;
        }

        _fitPending = false;
        var s = Child.DesiredSize;
        Zoom = Math.Min(1.0, Math.Min(ActualWidth / s.Width, ActualHeight / s.Height) * 0.96);
        _translate.X = (ActualWidth - s.Width * Zoom) / 2;
        _translate.Y = (ActualHeight - s.Height * Zoom) / 2;
    }

    /// <summary>Pan so the given point of the child (unscaled) is in the middle; keeps the zoom unless given.</summary>
    public void CenterOn(Point content, double? zoom = null)
    {
        if (zoom is { } z)
        {
            Zoom = z;
        }

        _translate.X = ActualWidth / 2 - content.X * Zoom;
        _translate.Y = ActualHeight / 2 - content.Y * Zoom;
    }

    private void ZoomAt(Point viewport, double factor)
    {
        var before = Zoom;
        Zoom = before * factor;
        var applied = Zoom / before;
        _translate.X = viewport.X - (viewport.X - _translate.X) * applied;
        _translate.Y = viewport.Y - (viewport.Y - _translate.Y) * applied;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ZoomAt(e.GetPosition(this), e.Delta > 0 ? 1.15 : 1 / 1.15);
        e.Handled = true;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        // Middle button pans anywhere; the left button pans only when not pressing a card or button.
        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && !IsOverInteractive(e.OriginalSource as DependencyObject)))
        {
            _dragStart = e.GetPosition(this);
            _dragOrigin = new Vector(_translate.X, _translate.Y);
            CaptureMouse();
            Cursor = Cursors.SizeAll;
        }

        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        if (_dragStart is { } start)
        {
            var d = e.GetPosition(this) - start;
            _translate.X = _dragOrigin.X + d.X;
            _translate.Y = _dragOrigin.Y + d.Y;
        }

        base.OnPreviewMouseMove(e);
    }

    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        if (_dragStart is not null)
        {
            _dragStart = null;
            ReleaseMouseCapture();
            Cursor = null;
        }

        base.OnPreviewMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        switch (e.Key)
        {
            case Key.OemPlus or Key.Add:
                ZoomAt(centre, 1.2);
                break;
            case Key.OemMinus or Key.Subtract:
                ZoomAt(centre, 1 / 1.2);
                break;
            case Key.D0 or Key.NumPad0:
                Fit();
                break;
            case Key.Left:
                _translate.X += 60;
                break;
            case Key.Right:
                _translate.X -= 60;
                break;
            case Key.Up:
                _translate.Y += 60;
                break;
            case Key.Down:
                _translate.Y -= 60;
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private bool IsOverInteractive(DependencyObject? d)
    {
        for (; d is not null && !ReferenceEquals(d, this); d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is System.Windows.Controls.Primitives.ButtonBase or FrameworkElement { Tag: "card" })
            {
                return true;
            }
        }

        return false;
    }
}
