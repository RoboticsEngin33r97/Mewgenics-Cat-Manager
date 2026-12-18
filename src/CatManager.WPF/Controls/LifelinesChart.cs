using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.WPF.Controls;

/// <summary>
/// The colony's lifelines: one bar per cat from its birthday to its last day (or today while alive), on game days, with
/// a dot for every litter it had. A life whose end the save does not date ends in a dashed stub. Hover shows the cat;
/// click selects it.
/// </summary>
public sealed class LifelinesChart : FrameworkElement
{
    public static readonly DependencyProperty LinesProperty = DependencyProperty.Register(
        nameof(Lines), typeof(IReadOnlyList<Lifeline>), typeof(LifelinesChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TodayProperty = DependencyProperty.Register(
        nameof(Today), typeof(long?), typeof(LifelinesChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
        nameof(Selected), typeof(CatId?), typeof(LifelinesChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public const double RowHeight = 9;
    private const double Bar = 6;
    private const double Axis = 26;
    private const double Left = 8;
    private const double Right = 12;

    public static readonly Brush Alive = Frozen(0x5F, 0xB3, 0x6B);
    public static readonly Brush Dead = Frozen(0x8E, 0x8E, 0x8E);
    public static readonly Brush Departed = Frozen(0x6C, 0x8E, 0xC8);
    public static readonly Brush Missing = Frozen(0xB0, 0x8A, 0x5A);
    private static readonly Brush Text = Frozen(0xB8, 0xB8, 0xB8);
    private static readonly Brush Highlight = Frozen(0xFF, 0xFF, 0xFF, 0x22);
    private static readonly Pen Grid = FrozenPen(Frozen(0x80, 0x80, 0x80, 0x40), 1, null);
    private static readonly Pen TodayPen = FrozenPen(Frozen(0xE0, 0xE0, 0xE0, 0xA0), 1, DashStyles.Dash);
    private static readonly Pen SelectedPen = FrozenPen(Brushes.White, 1.5, null);

    private int _hover = -1;

    public LifelinesChart()
    {
        ToolTipService.SetInitialShowDelay(this, 0);
        ToolTipService.SetBetweenShowDelay(this, 0);
        ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Mouse);
        Cursor = Cursors.Hand;
    }

    public IReadOnlyList<Lifeline>? Lines
    {
        get => (IReadOnlyList<Lifeline>?)GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    public long? Today
    {
        get => (long?)GetValue(TodayProperty);
        set => SetValue(TodayProperty, value);
    }

    public CatId? Selected
    {
        get => (CatId?)GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    public static Brush BrushOf(CatStatus status) => status switch
    {
        CatStatus.InHouse or CatStatus.OnAdventure => Alive,
        CatStatus.Dead => Dead,
        CatStatus.Departed => Departed,
        _ => Missing,
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        var rows = Lines?.Count ?? 0;
        var width = double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width;
        return new Size(width, Axis + (rows * RowHeight) + 4);
    }

    private (long From, long To) Range()
    {
        var lines = Lines!;
        var from = lines.Min(l => l.Born);
        var to = Math.Max(Today ?? from, lines.Max(l => Math.Max(l.End ?? l.Born, l.LitterDays.Count > 0 ? l.LitterDays[^1] : l.Born)));
        return (from, Math.Max(to, from + 1));
    }

    private double X(long day, (long From, long To) range) =>
        Left + ((day - range.From) / (double)(range.To - range.From) * (ActualWidth - Left - Right));

    /// <summary>Where a life without a dated end stops being drawn solid: its last litter, or its birth.</summary>
    private static long LastKnown(Lifeline l) => l.End ?? (l.LitterDays.Count > 0 ? l.LitterDays[^1] : l.Born);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (Lines is not { Count: > 0 } lines || ActualWidth < 60)
        {
            return;
        }

        var range = Range();
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var span = range.To - range.From;
        long step = span <= 15 ? 1 : span <= 40 ? 5 : span <= 120 ? 10 : span <= 300 ? 25 : 50;
        for (var d = (long)Math.Ceiling(range.From / (double)step) * step; d <= range.To; d += step)
        {
            var x = X(d, range);
            drawingContext.DrawLine(Grid, new Point(x, Axis - 4), new Point(x, RenderSize.Height));
            var label = new FormattedText(d.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, Text, dpi);
            drawingContext.DrawText(label, new Point(x - (label.Width / 2), 4));
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var top = Axis + (i * RowHeight);
            var selected = Selected == l.Cat;
            if (selected || i == _hover)
            {
                drawingContext.DrawRectangle(Highlight, null, new Rect(0, top - 1, ActualWidth, RowHeight));
            }

            var brush = BrushOf(l.Status);
            var x0 = X(l.Born, range);
            var x1 = Math.Max(x0 + 3, X(LastKnown(l), range));
            var rect = new Rect(x0, top + ((RowHeight - Bar) / 2) - 0.5, x1 - x0, Bar);
            drawingContext.DrawRoundedRectangle(brush, selected ? SelectedPen : null, rect, 3, 3);
            if (l.End is null)
            {
                // The life is over but the save has no day for its end.
                var stub = FrozenPen(brush, 2, DashStyles.Dot);
                drawingContext.DrawLine(stub, new Point(x1 + 2, rect.Top + (Bar / 2)), new Point(x1 + 22, rect.Top + (Bar / 2)));
            }

            foreach (var day in l.LitterDays)
            {
                drawingContext.DrawEllipse(Brushes.White, null, new Point(X(day, range), rect.Top + (Bar / 2)), 2.2, 2.2);
            }
        }

        if (Today is { } today)
        {
            var x = X(today, range);
            drawingContext.DrawLine(TodayPen, new Point(x, Axis - 4), new Point(x, RenderSize.Height));
        }
    }

    private int RowAt(Point p) =>
        Lines is { Count: > 0 } lines && p.Y >= Axis ? Math.Min(lines.Count - 1, (int)((p.Y - Axis) / RowHeight)) : -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        var row = RowAt(e.GetPosition(this));
        if (row == _hover)
        {
            return;
        }

        _hover = row;
        ToolTip = row < 0 ? null : Describe(Lines![row]);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        ToolTip = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonUp(e);
        if (RowAt(e.GetPosition(this)) is var row and >= 0)
        {
            Selected = Lines![row].Cat;
        }
    }

    private static string Describe(Lifeline l)
    {
        var end = l.Status switch
        {
            CatStatus.InHouse or CatStatus.OnAdventure => $"alive on day {l.End}",
            _ when l.End is not null => $"gone on day {l.End}",
            CatStatus.Dead => "died, day not recorded",
            CatStatus.Departed => "given away, day not recorded",
            _ => "left, day not recorded",
        };
        var litters = l.LitterDays.Count switch { 0 => "", 1 => " · 1 litter", var n => $" · {n} litters" };
        return $"{l.Name}: born day {l.Born}, {end}{litters}";
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b, byte a = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Brush brush, double thickness, DashStyle? dash)
    {
        var pen = new Pen(brush, thickness) { DashStyle = dash ?? DashStyles.Solid };
        pen.Freeze();
        return pen;
    }
}
