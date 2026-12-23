using System.Globalization;
using SkiaSharp;

namespace CatManager.Skia;

/// <summary>
/// Draws a chart for the phone, in density-independent units. Every chart has one series, so all share one colour and
/// need no legend; text keeps the text colours.
/// </summary>
public static class ChartDrawing
{
    private static readonly int[] Rounds = [1, 2, 5, 10];
    private const float Row = 38, PlotHeight = 190, Left = 34, Bottom = 22, Top = 10;
    private static readonly SKColor Mark = new(0x6F, 0xB1, 0xF2), Chosen = new(0xF2, 0xB8, 0x4B), Track = new(0x3A, 0x41, 0x4E),
        Text = new(0xF1, 0xF1, 0xF1), Muted = new(0xA9, 0xB1, 0xBD), Ground = new(0x2B, 0x30, 0x3A);

    public static float Height(SheetChart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return chart.Kind == SheetChartKind.Bars ? Math.Max(1, chart.Points.Count) * Row : PlotHeight;
    }

    /// <summary>The point under a finger, anywhere in its row or column; null outside.</summary>
    public static int? Hit(SheetChart chart, float width, SKPoint at)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var n = chart.Points.Count;
        var i = chart.Kind == SheetChartKind.Bars ? (int)Math.Floor(at.Y / Row) : (int)Math.Floor((at.X - Left) / ((width - Left) / Math.Max(1, n)));
        return i >= 0 && i < n ? i : null;
    }

    public static void Draw(SKCanvas canvas, float width, SheetChart chart, int? chosen)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(chart);
        using var font = new SKFont(SKTypeface.Default, 12);
        using var paint = new SKPaint { IsAntialias = true };
        if (chart.Points.Count == 0)
        {
            paint.Color = Muted;
            canvas.DrawText("No cat here has any.", 0, 16, font, paint);
        }
        else if (chart.Kind == SheetChartKind.Bars)
        {
            Bars(canvas, width, chart, font, paint);
        }
        else
        {
            Plot(canvas, width, chart, chosen, font, paint);
        }
    }

    private static void Bars(SKCanvas canvas, float width, SheetChart chart, SKFont font, SKPaint paint)
    {
        var max = Math.Max(chart.Points.Max(p => p.Value), double.Epsilon);
        for (var i = 0; i < chart.Points.Count; i++)
        {
            var (p, y) = (chart.Points[i], i * Row);
            var value = chart.Value(p);
            paint.Color = Muted;
            canvas.DrawText(value, width, y + 14, SKTextAlign.Right, font, paint);
            paint.Color = Text;
            canvas.DrawText(Cut(p.Label, width - font.MeasureText(value) - 12, font), 0, y + 14, font, paint);
            paint.Color = Track;
            canvas.DrawRoundRect(SKRect.Create(0, y + 20, width, 8), 4, 4, paint);
            if (p.Value > 0)
            {
                paint.Color = Mark;
                canvas.DrawRoundRect(SKRect.Create(0, y + 20, Math.Max(8, (float)(p.Value / max) * width), 8), 4, 4, paint);
            }
        }
    }

    private static void Plot(SKCanvas canvas, float width, SheetChart chart, int? chosen, SKFont font, SKPaint paint)
    {
        var line = chart.Kind == SheetChartKind.Line;
        var (lo, hi, step) = Scale(line ? chart.Points.Min(p => p.Value) : 0, chart.Points.Max(p => p.Value), whole: !line);
        if (!line)
        {
            hi = Math.Max(1, chart.Points.Max(p => p.Value)); // the tallest column fills the height, between two grid lines
        }

        var floor = PlotHeight - Bottom;
        float Y(double v) => (float)(floor - ((v - lo) / (hi - lo) * (floor - Top)));
        var slot = (width - Left) / chart.Points.Count;
        float X(int i) => Left + ((i + 0.5f) * slot);

        paint.StrokeWidth = 1;
        for (var k = 0; lo + (k * step) <= hi + (step / 1000); k++)
        {
            var v = lo + (k * step);
            paint.Color = Track;
            canvas.DrawLine(Left, Y(v), width, Y(v), paint);
            paint.Color = Muted;
            canvas.DrawText(v.ToString("0.##", CultureInfo.InvariantCulture), Left - 6, Y(v) + 4, SKTextAlign.Right, font, paint);
        }

        // As many labels under the axis as fit: every one, or every second, third…
        var widest = chart.Points.Max(p => font.MeasureText(p.Label)) + 8;
        var every = Math.Max(1, (int)Math.Ceiling(widest / slot));
        paint.Color = Muted;
        var taken = 0f;
        for (var i = 0; i < chart.Points.Count; i += every)
        {
            var half = font.MeasureText(chart.Points[i].Label) / 2;
            var x = Math.Clamp(X(i), Math.Min(half, width - half), width - half);
            if (x - half < taken)
            {
                continue; // the last one, moved in from the edge
            }

            taken = x + half + 6;
            canvas.DrawText(chart.Points[i].Label, x, PlotHeight - 5, SKTextAlign.Center, font, paint);
        }

        if (line)
        {
            using var path = new SKPath();
            path.MoveTo(X(0), Y(chart.Points[0].Value));
            for (var i = 1; i < chart.Points.Count; i++)
            {
                path.LineTo(X(i), Y(chart.Points[i].Value));
            }

            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 2;
            paint.StrokeJoin = SKStrokeJoin.Round;
            paint.Color = Mark;
            canvas.DrawPath(path, paint);
            paint.Style = SKPaintStyle.Fill;
            for (var i = 0; i < chart.Points.Count; i++)
            {
                var at = new SKPoint(X(i), Y(chart.Points[i].Value));
                paint.Color = Ground;
                canvas.DrawCircle(at, 6, paint);
                paint.Color = i == chosen ? Chosen : Mark;
                canvas.DrawCircle(at, i == chosen ? 5.5f : 4, paint);
            }

            return;
        }

        var thick = Math.Clamp(slot - 2, 1, 28);
        var round = Math.Min(4, thick / 2);
        for (var i = 0; i < chart.Points.Count; i++)
        {
            if (chart.Points[i].Value <= 0)
            {
                continue;
            }

            paint.Color = i == chosen ? Chosen : Mark;
            var bar = new SKRect(X(i) - (thick / 2), Y(chart.Points[i].Value), X(i) + (thick / 2), floor);
            using var shape = new SKRoundRect();
            shape.SetRectRadii(bar, [new(round, round), new(round, round), SKPoint.Empty, SKPoint.Empty]);
            canvas.DrawRoundRect(shape, paint);
        }
    }

    /// <summary>Round steps (1, 2 or 5 times a power of ten), about four of them, that take in both values.</summary>
    internal static (double Low, double High, double Step) Scale(double min, double max, bool whole)
    {
        var span = max > min ? max - min : Math.Max(Math.Abs(max) * 0.1, 1);
        var raw = span / 4;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = Rounds.First(m => m * power >= raw * 0.999) * power;
        if (whole)
        {
            step = Math.Max(1, step);
        }

        var low = Math.Floor((min / step) + 1e-9) * step;
        var high = Math.Ceiling((max / step) - 1e-9) * step;
        return (low, high > low ? high : low + step, step);
    }

    private static string Cut(string text, float room, SKFont font)
    {
        if (font.MeasureText(text) <= room)
        {
            return text;
        }

        while (text.Length > 1 && font.MeasureText(text + "…") > room)
        {
            text = text[..^1];
        }

        return text.TrimEnd() + "…";
    }
}
