using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;

namespace CatManager.WPF.Portraits;

/// <summary>
/// Turns a composed <see cref="CatPicture"/> into a frozen WPF vector drawing. Safe to call off the UI thread:
/// everything created here is frozen. Geometries and bitmaps are cached and shared between cats.
/// </summary>
public sealed class ArtDrawingBuilder
{
    private readonly Dictionary<(SwfShape, int, bool), Geometry> _geometry = [];
    private readonly Dictionary<(SwfDocument, int), BitmapSource?> _bitmaps = [];
    private readonly Lock _lock = new();

    public Drawing Build(CatPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var drawing = Node(picture.Root, picture.Palette) ?? new DrawingGroup();
        drawing.Freeze();
        return drawing;
    }

    private DrawingGroup? Node(ArtNode node, IReadOnlyList<SwfColor> palette)
    {
        switch (node)
        {
            case ArtShape s:
                return Shape(s, palette);
            case ArtGroup g:
            {
                var group = new DrawingGroup();
                foreach (var c in g.Children)
                {
                    if (Node(c, palette) is { } d)
                    {
                        group.Children.Add(d);
                    }
                }

                if (group.Children.Count == 0)
                {
                    return null;
                }

                if (g.Matrix != SwfMatrix.Identity)
                {
                    group.Transform = new MatrixTransform(ToMatrix(g.Matrix));
                }

                return group;
            }

            case ArtClip c:
            {
                var group = new DrawingGroup();
                foreach (var child in c.Children)
                {
                    if (Node(child, palette) is { } d)
                    {
                        group.Children.Add(d);
                    }
                }

                var mask = new GeometryGroup { FillRule = FillRule.Nonzero };
                foreach (var m in c.Mask)
                {
                    var matrix = ToMatrix(m.Matrix);
                    for (var i = 0; i < m.Shape.Fills.Count; i++)
                    {
                        if (m.IsSpeck(i))
                        {
                            continue;
                        }

                        var geo = Geometry(m.Shape, i, closed: true).Clone();
                        geo.Transform = new MatrixTransform(matrix);
                        mask.Children.Add(geo);
                    }
                }

                // A mask that is nothing but specks (see ArtMask.IsSpeck) hides what it clips, as in the game.
                if (mask.Children.Count == 0)
                {
                    return null;
                }

                group.ClipGeometry = mask;
                return group.Children.Count == 0 ? null : group;
            }

            default:
                return null;
        }
    }

    private DrawingGroup? Shape(ArtShape s, IReadOnlyList<SwfColor> palette)
    {
        var group = new DrawingGroup();
        Color Resolve(SwfColor c)
        {
            var p = s.Paletted ? CatArtComposer.ResolvePalette(c, palette) : c;
            var t = s.ColorTransform.Apply(p);
            return Color.FromArgb(t.A, t.R, t.G, t.B);
        }

        for (var i = 0; i < s.Shape.Fills.Count; i++)
        {
            var fill = s.Shape.Fills[i];
            Brush? brush = fill.Fill switch
            {
                SwfSolidFill f when f.Color.A > 0 => new SolidColorBrush(Resolve(f.Color)),
                SwfGradientFill g => Gradient(g, Resolve),
                SwfBitmapFill b => BitmapBrush(s.Document, b, s.ColorTransform),
                _ => null,
            };
            if (brush is null)
            {
                continue;
            }

            group.Children.Add(new GeometryDrawing(brush, null, Geometry(s.Shape, i, closed: true)));
        }

        for (var i = 0; i < s.Shape.Strokes.Count; i++)
        {
            var st = s.Shape.Strokes[i];
            if (st.Color.A == 0)
            {
                continue;
            }

            var pen = new Pen(new SolidColorBrush(Resolve(st.Color)), Math.Max(st.Width, 20))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            group.Children.Add(new GeometryDrawing(null, pen, Geometry(s.Shape, i, closed: false)));
        }

        return group.Children.Count == 0 ? null : group;
    }

    private static GradientBrush Gradient(SwfGradientFill g, Func<SwfColor, Color> resolve)
    {
        var stops = new GradientStopCollection(g.Stops.Select(s => new GradientStop(resolve(s.Color), s.Ratio / 255.0)));
        GradientBrush brush = g.Radial
            ? new RadialGradientBrush(stops) { Center = new Point(0, 0), GradientOrigin = new Point(0, 0), RadiusX = 16384, RadiusY = 16384 }
            : new LinearGradientBrush(stops, new Point(-16384, 0), new Point(16384, 0));
        brush.MappingMode = BrushMappingMode.Absolute;
        brush.Transform = new MatrixTransform(ToMatrix(g.Matrix));
        return brush;
    }

    private ImageBrush? BitmapBrush(SwfDocument doc, SwfBitmapFill fill, SwfColorTransform cx)
    {
        BitmapSource? bmp;
        lock (_lock)
        {
            if (!_bitmaps.TryGetValue((doc, fill.BitmapId), out bmp))
            {
                var b = doc.Bitmap(fill.BitmapId);
                if (b is not null)
                {
                    bmp = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Pbgra32, null, b.PremultipliedBgra, b.Width * 4);
                    bmp.Freeze();
                }

                _bitmaps[(doc, fill.BitmapId)] = bmp;
            }
        }

        if (bmp is null)
        {
            return null;
        }

        return new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.Fill,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight),
            Transform = new MatrixTransform(ToMatrix(fill.Matrix)),
            Opacity = Math.Clamp(cx.Am, 0, 1),
        };
    }

    /// <summary>Fill <paramref name="index"/> (closed) or stroke <paramref name="index"/> (open) of a shape as frozen geometry.</summary>
    private Geometry Geometry(SwfShape shape, int index, bool closed)
    {
        lock (_lock)
        {
            if (_geometry.TryGetValue((shape, index, closed), out var cached))
            {
                return cached;
            }

            var segs = closed ? shape.Fills[index].Segments : shape.Strokes[index].Segments;
            var geo = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var ctx = geo.Open())
            {
                SwfPoint? pos = null;
                foreach (var s in segs)
                {
                    if (pos != s.Start)
                    {
                        ctx.BeginFigure(P(s.Start), isFilled: closed, isClosed: closed);
                    }

                    if (s.Control is { } c)
                    {
                        ctx.QuadraticBezierTo(P(c), P(s.End), isStroked: true, isSmoothJoin: true);
                    }
                    else
                    {
                        ctx.LineTo(P(s.End), isStroked: true, isSmoothJoin: true);
                    }

                    pos = s.End;
                }
            }

            geo.Freeze();
            _geometry[(shape, index, closed)] = geo;
            return geo;
        }

        static Point P(SwfPoint p) => new(p.X, p.Y);
    }

    private static Matrix ToMatrix(SwfMatrix m) => new(m.A, m.B, m.C, m.D, m.Tx, m.Ty);
}
