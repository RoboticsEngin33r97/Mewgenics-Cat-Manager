using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CatManager.Analytics;

namespace CatManager.WPF.Controls;

public enum ChartKind
{
    /// <summary>Vertical bars from a zero baseline (counts, histograms).</summary>
    Column,

    /// <summary>Horizontal bars, labels on the left (long category names, top-N lists).</summary>
    Bar,

    /// <summary>A 2 px line with markers (change over an ordered axis).</summary>
    Line,

    /// <summary>A ring of parts of a whole, with a legend. Use for few categories only.</summary>
    Donut,
}

/// <summary>
/// A small dependency-free chart for <see cref="DataPoint"/> lists, drawn in OnRender. It follows the project's
/// chart rules: one axis, thin marks with a 4 px rounded data end and a 2 px surface gap, one series colour for
/// single-series charts and fixed-order categorical colours for a donut, text in text colours, and a hover tooltip
/// on every mark. Colours are the validated reference palette (light and dark steps).
/// </summary>
public sealed class ChartView : FrameworkElement
{
    private static readonly string[] LightSeries = ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647"];
    private static readonly string[] DarkSeries = ["#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b", "#0aac23", "#9887ef", "#eb6263"];
    private const int MaxDonutSlices = 6;

    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(ChartView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(ChartKind), typeof(ChartView),
        new FrameworkPropertyMetadata(ChartKind.Column, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ValueFormatProperty = DependencyProperty.Register(nameof(ValueFormat), typeof(string), typeof(ChartView),
        new FrameworkPropertyMetadata("0", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string), typeof(ChartView),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly List<(Rect Hit, string Text)> _hits = [];
    private readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };

    public ChartView()
    {
        ToolTip = _tip;
        ToolTipService.SetInitialShowDelay(this, 0);
        ToolTipService.SetShowDuration(this, 60000);
        SnapsToDevicePixels = true;
    }

    public IEnumerable? Points
    {
        get => (IEnumerable?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public ChartKind Kind
    {
        get => (ChartKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>.NET number format for values, e.g. "0" or "0.00".</summary>
    public string ValueFormat
    {
        get => (string)GetValue(ValueFormatProperty);
        set => SetValue(ValueFormatProperty, value);
    }

    /// <summary>Unit appended to values in tooltips, e.g. " cats".</summary>
    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    private List<DataPoint> Data => Points?.OfType<DataPoint>().ToList() ?? [];

    protected override Size MeasureOverride(Size availableSize)
    {
        var n = Data.Count;
        var h = Kind switch
        {
            ChartKind.Bar => Math.Max(60, n * 26 + 12),
            ChartKind.Donut => 190,
            _ => 210,
        };
        return new Size(double.IsInfinity(availableSize.Width) ? 420 : availableSize.Width, h);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        var hit = _hits.FirstOrDefault(h => h.Hit.Contains(p));
        if (hit.Text is null)
        {
            _tip.IsOpen = false;
            return;
        }

        if (!Equals(_tip.Content, hit.Text))
        {
            _tip.Content = hit.Text;
        }

        _tip.IsOpen = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _tip.IsOpen = false;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var dc = drawingContext;
        _hits.Clear();
        var data = Data;
        var text = Brush("TextFillColorPrimaryBrush", Brushes.White);
        var muted = Brush("TextFillColorSecondaryBrush", Brushes.Gray);
        var dark = IsDark(text);
        var surface = Brush("CardBackgroundFillColorDefaultBrush", Brushes.Transparent);
        var gridPen = new Pen(muted, 1) { DashStyle = new DashStyle([2, 3], 0) };
        gridPen.Freeze();
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // hit testing everywhere

        if (data.Count == 0 || data.All(d => d.Value == 0))
        {
            dc.DrawText(Text("No data for this selection", muted, 12), new Point(4, 4));
            return;
        }

        switch (Kind)
        {
            case ChartKind.Bar:
                DrawBars(dc, data, text, muted, Series(0, dark));
                break;
            case ChartKind.Donut:
                DrawDonut(dc, data, text, muted, surface, dark);
                break;
            default:
                DrawColumns(dc, data, text, muted, gridPen, Series(0, dark), Kind == ChartKind.Line);
                break;
        }
    }

    private string Format(double v) => v.ToString(ValueFormat, CultureInfo.InvariantCulture);

    private string Tip(DataPoint d, double? share = null) =>
        $"{d.Label}: {Format(d.Value)}{Unit}" + (share is { } s ? $" ({s * 100:0.#} %)" : "") + (d.Detail is null ? "" : $"\n{d.Detail}");

    private void DrawColumns(DrawingContext dc, List<DataPoint> data, Brush text, Brush muted, Pen gridPen, Brush series, bool line)
    {
        const double left = 40, top = 10, bottom = 34;
        var w = Math.Max(10, ActualWidth - left - 8);
        var h = Math.Max(10, ActualHeight - top - bottom);
        var max = NiceMax(data.Max(d => d.Value));
        var min = line ? Math.Min(0, data.Min(d => d.Value)) : 0;
        double Y(double v) => top + h - (v - min) / (max - min) * h;

        // Recessive grid: four dashed lines with values on the single axis.
        for (var i = 0; i <= 4; i++)
        {
            var v = min + (max - min) * i / 4;
            var y = Y(v);
            dc.DrawLine(gridPen, new Point(left, y), new Point(left + w, y));
            var t = Text(Format(v), muted, 10);
            dc.DrawText(t, new Point(left - 6 - t.Width, y - t.Height / 2));
        }

        var slot = w / data.Count;
        var labelEvery = (int)Math.Ceiling(data.Count / Math.Max(1, w / 46));
        var centres = new List<Point>();
        for (var i = 0; i < data.Count; i++)
        {
            var d = data[i];
            var cx = left + slot * (i + 0.5);
            var y = Y(d.Value);
            centres.Add(new Point(cx, y));
            if (!line)
            {
                var bw = Math.Min(24, Math.Max(2, slot - 2)); // 2 px surface gap between neighbours
                if (d.Value > 0)
                {
                    dc.DrawGeometry(series, null, RoundedTop(new Rect(cx - bw / 2, y, bw, Y(0) - y), Math.Min(4, bw / 2)));
                }

                var lbl = Text(Format(d.Value), text, 10);
                if (data.Count <= 16 && d.Value > 0 && lbl.Width <= slot)
                {
                    dc.DrawText(lbl, new Point(cx - lbl.Width / 2, y - lbl.Height - 1));
                }
            }

            if (i % labelEvery == 0)
            {
                var axis = Text(d.Label, muted, 10, Math.Max(20, slot * labelEvery - 2));
                dc.DrawText(axis, new Point(cx - axis.Width / 2, top + h + 4));
            }

            _hits.Add((new Rect(left + slot * i, top - 6, slot, h + 12), Tip(d)));
        }

        if (line)
        {
            var pen = new Pen(series, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(centres[0], false, false);
                g.PolyLineTo(centres.Skip(1).ToList(), true, true);
            }

            dc.DrawGeometry(null, pen, geo);
            var ring = new Pen(Brush("CardBackgroundFillColorDefaultBrush", Brushes.Black), 2);
            foreach (var c in centres)
            {
                dc.DrawEllipse(series, ring, c, 4, 4);
            }
        }

        dc.DrawLine(new Pen(muted, 1), new Point(left, Y(0)), new Point(left + w, Y(0)));
    }

    private void DrawBars(DrawingContext dc, List<DataPoint> data, Brush text, Brush muted, Brush series)
    {
        var labelWidth = Math.Min(ActualWidth * 0.42, data.Max(d => Text(d.Label, text, 11).Width) + 8);
        var left = labelWidth + 4;
        var w = Math.Max(10, ActualWidth - left - 48);
        var max = data.Max(d => d.Value);
        const double row = 26, bh = 16;
        for (var i = 0; i < data.Count; i++)
        {
            var d = data[i];
            var y = 6 + i * row;
            var name = Text(d.Label, text, 11, labelWidth - 6);
            dc.DrawText(name, new Point(labelWidth - 4 - name.Width, y + (bh - name.Height) / 2));
            var len = max <= 0 ? 0 : d.Value / max * w;
            if (len > 0)
            {
                dc.DrawGeometry(series, null, RoundedRight(new Rect(left, y, len, bh), Math.Min(4, len / 2)));
            }

            var v = Text(Format(d.Value), text, 10);
            dc.DrawText(v, new Point(left + len + 4, y + (bh - v.Height) / 2));
            _hits.Add((new Rect(0, y - 4, ActualWidth, row), Tip(d)));
        }

        dc.DrawLine(new Pen(muted, 1), new Point(left, 2), new Point(left, 6 + data.Count * row - 8));
    }

    private void DrawDonut(DrawingContext dc, List<DataPoint> data, Brush text, Brush muted, Brush surface, bool dark)
    {
        // Few slices only: beyond the cap the smallest fold into "Other" (colours never cycle).
        var slices = data.Where(d => d.Value > 0).OrderByDescending(d => d.Value).ToList();
        if (slices.Count > MaxDonutSlices)
        {
            var other = slices.Skip(MaxDonutSlices - 1).ToList();
            slices = [.. slices.Take(MaxDonutSlices - 1), new DataPoint("Other", other.Sum(o => o.Value), string.Join(", ", other.Select(o => o.Label)))];
        }

        var total = slices.Sum(d => d.Value);
        var r = Math.Min(ActualHeight, 180) / 2 - 6;
        var c = new Point(r + 8, ActualHeight / 2);
        var gap = new Pen(surface is SolidColorBrush { Color.A: > 0 } ? surface : Brush("ApplicationBackgroundBrush", Brushes.Black), 2);
        double angle = -90;
        for (var i = 0; i < slices.Count; i++)
        {
            var d = slices[i];
            var sweep = d.Value / total * 360;
            var fill = Series(i, dark);
            dc.DrawGeometry(fill, gap, Sector(c, r, r * 0.58, angle, sweep));
            angle += sweep;

            var ly = 14 + i * 24;
            var lx = c.X + r + 18;
            dc.DrawRoundedRectangle(fill, null, new Rect(lx, ly + 2, 10, 10), 2, 2);
            var label = Text($"{d.Label}  {Format(d.Value)} ({d.Value / total * 100:0} %)", text, 11, Math.Max(40, ActualWidth - lx - 18));
            dc.DrawText(label, new Point(lx + 16, ly));
            _hits.Add((new Rect(lx, ly - 2, ActualWidth - lx, 22), Tip(d, d.Value / total)));
        }

        _hits.Add((new Rect(c.X - r, c.Y - r, 2 * r, 2 * r), string.Join("\n", slices.Select(s => Tip(s, s.Value / total)))));
        var centre = Text(Format(total), text, 15);
        dc.DrawText(centre, new Point(c.X - centre.Width / 2, c.Y - centre.Height / 2));
        _ = muted;
    }

    private static Geometry Sector(Point c, double r, double inner, double start, double sweep)
    {
        if (sweep >= 359.99)
        {
            return new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(c, r, r), new EllipseGeometry(c, inner, inner));
        }

        Point P(double radius, double deg) => new(c.X + radius * Math.Cos(deg * Math.PI / 180), c.Y + radius * Math.Sin(deg * Math.PI / 180));
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            var large = sweep > 180;
            g.BeginFigure(P(r, start), true, true);
            g.ArcTo(P(r, start + sweep), new Size(r, r), 0, large, SweepDirection.Clockwise, true, true);
            g.LineTo(P(inner, start + sweep), true, true);
            g.ArcTo(P(inner, start), new Size(inner, inner), 0, large, SweepDirection.Counterclockwise, true, true);
        }

        geo.Freeze();
        return geo;
    }

    /// <summary>A bar rounded at its data end (top), square at the baseline.</summary>
    private static StreamGeometry RoundedTop(Rect rect, double radius)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            radius = Math.Min(radius, rect.Height);
            g.BeginFigure(new Point(rect.Left, rect.Bottom), true, true);
            g.LineTo(new Point(rect.Left, rect.Top + radius), true, false);
            g.ArcTo(new Point(rect.Left + radius, rect.Top), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(rect.Right - radius, rect.Top), true, false);
            g.ArcTo(new Point(rect.Right, rect.Top + radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(rect.Right, rect.Bottom), true, false);
        }

        geo.Freeze();
        return geo;
    }

    /// <summary>A horizontal bar rounded at its data end (right).</summary>
    private static StreamGeometry RoundedRight(Rect rect, double radius)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            radius = Math.Min(radius, rect.Width);
            g.BeginFigure(new Point(rect.Left, rect.Top), true, true);
            g.LineTo(new Point(rect.Right - radius, rect.Top), true, false);
            g.ArcTo(new Point(rect.Right, rect.Top + radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(rect.Right, rect.Bottom - radius), true, false);
            g.ArcTo(new Point(rect.Right - radius, rect.Bottom), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            g.LineTo(new Point(rect.Left, rect.Bottom), true, false);
        }

        geo.Freeze();
        return geo;
    }

    private static double NiceMax(double v)
    {
        if (v <= 0)
        {
            return 1;
        }

        var mag = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var step in new[] { 1, 2, 2.5, 5, 10 })
        {
            if (v <= step * mag)
            {
                return step * mag;
            }
        }

        return 10 * mag;
    }

    private Brush Brush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    private static bool IsDark(Brush text) => text is SolidColorBrush s && 0.2126 * s.Color.R + 0.7152 * s.Color.G + 0.0722 * s.Color.B > 128;

    private static SolidColorBrush Series(int slot, bool dark)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString((dark ? DarkSeries : LightSeries)[slot % 8]));
        b.Freeze();
        return b;
    }

    private FormattedText Text(string s, Brush brush, double size, double maxWidth = 0)
    {
        var t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip) { Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 };
        if (maxWidth > 0)
        {
            t.MaxTextWidth = maxWidth;
        }

        return t;
    }
}
