using System.Runtime.InteropServices;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using SkiaSharp;

namespace CatManager.Skia;

/// <summary>
/// Draws composed cats and icons (<see cref="CatPicture"/>) with Skia, for the phone app. Follows the desktop's
/// ArtDrawingBuilder rule for rule, so both show the same cat. Outlines and bitmaps are kept in memory and shared
/// between cats; nothing is written anywhere. Any thread may record.
/// </summary>
public sealed class SkiaArt : IDisposable
{
    private readonly Dictionary<(SwfShape, int, bool), SKPath> _paths = [];
    private readonly Dictionary<(SwfDocument, int), SKImage?> _images = [];
    private readonly Lock _lock = new();

    /// <summary>Records a picture for quick replay. Its <see cref="SKPicture.CullRect"/> is what it covers, in twips.</summary>
    /// <returns>Null when nothing is drawn.</returns>
    public SKPicture? Record(CatPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        lock (_lock)
        {
            var bounds = Bounds(picture.Root, SKMatrix.Identity);
            if (bounds.IsEmpty)
            {
                return null;
            }

            using var recorder = new SKPictureRecorder();
            Draw(recorder.BeginRecording(bounds), picture.Root, picture.Palette);
            return recorder.EndRecording();
        }
    }

    /// <summary>The matrix that fits <paramref name="art"/> into <paramref name="target"/>, centred, keeping its shape.</summary>
    public static SKMatrix Fit(SKRect art, SKRect target)
    {
        if (art.Width <= 0 || art.Height <= 0)
        {
            return SKMatrix.Identity;
        }

        var k = Math.Min(target.Width / art.Width, target.Height / art.Height);
        return new SKMatrix(k, 0, target.MidX - (art.MidX * k), 0, k, target.MidY - (art.MidY * k), 0, 0, 1);
    }

    private void Draw(SKCanvas canvas, ArtNode node, IReadOnlyList<SwfColor> palette)
    {
        switch (node)
        {
            case ArtShape s:
                DrawShape(canvas, s, palette);
                break;
            case ArtGroup g:
                canvas.Save();
                canvas.Concat(Matrix(g.Matrix));
                foreach (var c in g.Children)
                {
                    Draw(canvas, c, palette);
                }

                canvas.Restore();
                break;
            case ArtClip c:
                // A mask that is nothing but specks (see ArtMask.IsSpeck) hides what it clips, as in the game.
                using (var mask = Mask(c))
                {
                    if (mask.IsEmpty)
                    {
                        break;
                    }

                    canvas.Save();
                    canvas.ClipPath(mask, SKClipOperation.Intersect, antialias: true);
                    foreach (var child in c.Children)
                    {
                        Draw(canvas, child, palette);
                    }

                    canvas.Restore();
                }

                break;
        }
    }

    private SKPath Mask(ArtClip clip)
    {
        var mask = new SKPath { FillType = SKPathFillType.Winding };
        foreach (var m in clip.Mask)
        {
            var matrix = Matrix(m.Matrix);
            for (var i = 0; i < m.Shape.Fills.Count; i++)
            {
                if (!m.IsSpeck(i))
                {
                    mask.AddPath(Path(m.Shape, i, closed: true), in matrix);
                }
            }
        }

        return mask;
    }

    private void DrawShape(SKCanvas canvas, ArtShape s, IReadOnlyList<SwfColor> palette)
    {
        SKColor Resolve(SwfColor c)
        {
            var t = s.ColorTransform.Apply(s.Paletted ? CatArtComposer.ResolvePalette(c, palette) : c);
            return new SKColor(t.R, t.G, t.B, t.A);
        }

        for (var i = 0; i < s.Shape.Fills.Count; i++)
        {
            using var paint = new SKPaint { IsAntialias = true };
            using var shader = s.Shape.Fills[i].Fill switch
            {
                SwfGradientFill g => Gradient(g, Resolve),
                SwfBitmapFill b => Bitmap(s.Document, b),
                _ => null,
            };
            switch (s.Shape.Fills[i].Fill)
            {
                case SwfSolidFill { Color.A: > 0 } f:
                    paint.Color = Resolve(f.Color);
                    break;
                case SwfBitmapFill when shader is not null:
                    paint.Color = SKColors.White.WithAlpha((byte)Math.Round(Math.Clamp(s.ColorTransform.Am, 0, 1) * 255));
                    break;
                case SwfGradientFill:
                    break;
                default:
                    continue;
            }

            paint.Shader = shader;
            canvas.DrawPath(Path(s.Shape, i, closed: true), paint);
        }

        for (var i = 0; i < s.Shape.Strokes.Count; i++)
        {
            var st = s.Shape.Strokes[i];
            if (st.Color.A == 0)
            {
                continue;
            }

            using var paint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = StrokeWidth(st),
                StrokeCap = SKStrokeCap.Round,
                StrokeJoin = SKStrokeJoin.Round,
                Color = Resolve(st.Color),
            };
            canvas.DrawPath(Path(s.Shape, i, closed: false), paint);
        }
    }

    private static float StrokeWidth(SwfStrokePath stroke) => Math.Max(stroke.Width, 20);

    private static SKShader Gradient(SwfGradientFill g, Func<SwfColor, SKColor> resolve)
    {
        var colours = g.Stops.Select(s => resolve(s.Color)).ToArray();
        var at = g.Stops.Select(s => s.Ratio / 255f).ToArray();
        var matrix = Matrix(g.Matrix);
        return g.Radial
            ? SKShader.CreateRadialGradient(SKPoint.Empty, 16384, colours, at, SKShaderTileMode.Clamp, matrix)
            : SKShader.CreateLinearGradient(new SKPoint(-16384, 0), new SKPoint(16384, 0), colours, at, SKShaderTileMode.Clamp, matrix);
    }

    private SKShader? Bitmap(SwfDocument doc, SwfBitmapFill fill)
    {
        if (!_images.TryGetValue((doc, fill.BitmapId), out var image))
        {
            if (doc.Bitmap(fill.BitmapId) is { } b)
            {
                var pin = GCHandle.Alloc(b.PremultipliedBgra, GCHandleType.Pinned);
                try
                {
                    image = SKImage.FromPixelCopy(new SKImageInfo(b.Width, b.Height, SKColorType.Bgra8888, SKAlphaType.Premul), pin.AddrOfPinnedObject(), b.Width * 4);
                }
                finally
                {
                    pin.Free();
                }
            }

            _images[(doc, fill.BitmapId)] = image;
        }

        return image?.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, new SKSamplingOptions(SKFilterMode.Linear), Matrix(fill.Matrix));
    }

    /// <summary>Fill <paramref name="index"/> (closed) or stroke <paramref name="index"/> (open) of a shape.</summary>
    private SKPath Path(SwfShape shape, int index, bool closed)
    {
        if (_paths.TryGetValue((shape, index, closed), out var path))
        {
            return path;
        }

        path = new SKPath { FillType = SKPathFillType.Winding };
        SwfPoint? pos = null;
        foreach (var s in closed ? shape.Fills[index].Segments : shape.Strokes[index].Segments)
        {
            if (pos != s.Start)
            {
                if (closed && pos is not null)
                {
                    path.Close();
                }

                path.MoveTo(s.Start.X, s.Start.Y);
            }

            if (s.Control is { } c)
            {
                path.QuadTo(c.X, c.Y, s.End.X, s.End.Y);
            }
            else
            {
                path.LineTo(s.End.X, s.End.Y);
            }

            pos = s.End;
        }

        if (closed && pos is not null)
        {
            path.Close();
        }

        return _paths[(shape, index, closed)] = path;
    }

    private SKRect Bounds(ArtNode node, SKMatrix at)
    {
        var bounds = SKRect.Empty;
        switch (node)
        {
            case ArtShape s:
                for (var i = 0; i < s.Shape.Fills.Count; i++)
                {
                    bounds = Union(bounds, TightBounds(Path(s.Shape, i, closed: true), at));
                }

                for (var i = 0; i < s.Shape.Strokes.Count; i++)
                {
                    var r = Path(s.Shape, i, closed: false).TightBounds;
                    var half = StrokeWidth(s.Shape.Strokes[i]) / 2;
                    r.Inflate(half, half);
                    bounds = Union(bounds, at.MapRect(r));
                }

                return bounds;
            case ArtGroup g:
                var inner = at.PreConcat(Matrix(g.Matrix));
                return g.Children.Aggregate(bounds, (b, c) => Union(b, Bounds(c, inner)));
            case ArtClip c:
                using (var mask = Mask(c))
                {
                    var children = c.Children.Aggregate(bounds, (b, x) => Union(b, Bounds(x, at)));
                    return mask.IsEmpty ? bounds : SKRect.Intersect(children, TightBounds(mask, at));
                }

            default:
                return bounds;
        }
    }

    /// <summary>The bounds of the turned outline itself, not of its turned box, which would leave empty space around a cat.</summary>
    private static SKRect TightBounds(SKPath path, SKMatrix at)
    {
        using var moved = new SKPath();
        path.Transform(in at, moved);
        return moved.TightBounds;
    }

    private static SKRect Union(SKRect a, SKRect b) => a.IsEmpty ? b : b.IsEmpty ? a : SKRect.Union(a, b);

    private static SKMatrix Matrix(SwfMatrix m) => new((float)m.A, (float)m.C, (float)m.Tx, (float)m.B, (float)m.D, (float)m.Ty, 0, 0, 1);

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var p in _paths.Values)
            {
                p.Dispose();
            }

            foreach (var i in _images.Values)
            {
                i?.Dispose();
            }

            _paths.Clear();
            _images.Clear();
        }
    }
}
