using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.WPF.Portraits;

/// <summary>One cat in a photo: its look, the pose (an animation label and frame), its face and facing.</summary>
public sealed record PhotoCat(string Name, CatAppearance Appearance, string Label, int Frame, CatFace Face, bool Mirror);

public enum PhotoBackground
{
    Studio,
    Sunset,
    Night,
    Meadow,
    White,
    Transparent,
}

/// <param name="CatHeight">Height in pixels of the tallest cat; the picture's size follows from it.</param>
public sealed record PhotoOptions(PhotoBackground Background, bool ShowNames, string? Caption, double CatHeight);

/// <summary>
/// Takes portraits and group photos: the cats are drawn in the chosen poses from the game's art (in memory), side by side
/// on one floor, and rendered to a bitmap. Saving writes a PNG of that photo only, never the game's own files.
/// </summary>
public sealed class CatPhotoService(PortraitService portraits)
{
    /// <summary>Composes the photo; null when the game's art is unavailable or no cat could be drawn. Call on the UI thread.</summary>
    public async Task<BitmapSource?> RenderAsync(IReadOnlyList<PhotoCat> cats, PhotoOptions options)
    {
        ArgumentNullException.ThrowIfNull(cats);
        ArgumentNullException.ThrowIfNull(options);
        if (cats.Count == 0 || await portraits.ComposerAsync() is not { CanAnimate: true } composer)
        {
            return null;
        }

        var builder = portraits.Builder;
        var drawings = await Task.Run(() => cats.Select(c => (Cat: c, Drawing: Draw(composer, builder, c))).Where(x => x.Drawing is not null).ToList());
        if (drawings.Count == 0)
        {
            return null;
        }

        var tallest = drawings.Max(d => d.Drawing!.Bounds.Height);
        var scale = options.CatHeight / tallest;
        var gap = options.CatHeight * 0.12;
        var margin = options.CatHeight * 0.18;
        var nameSize = Math.Max(12, options.CatHeight * 0.075);
        var captionSize = Math.Max(16, options.CatHeight * 0.11);
        var hasCaption = !string.IsNullOrWhiteSpace(options.Caption);
        var top = margin + (hasCaption ? captionSize * 1.6 : 0);
        var floor = top + options.CatHeight;
        var widths = drawings.Select(d => d.Drawing!.Bounds.Width * scale).ToList();
        var width = Math.Ceiling((margin * 2) + widths.Sum() + (gap * (drawings.Count - 1)));
        var height = Math.Ceiling(floor + (options.ShowNames ? nameSize * 2.4 : 0) + margin);
        width = Math.Max(width, options.CatHeight * 0.9);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            DrawBackground(dc, options.Background, width, height, floor);
            if (hasCaption)
            {
                var caption = Text(options.Caption!.Trim(), captionSize, FontWeights.SemiBold, Ink(options.Background));
                dc.DrawText(caption, new Point((width - caption.Width) / 2, margin * 0.8));
            }

            var x = (width - widths.Sum() - (gap * (drawings.Count - 1))) / 2;
            for (var i = 0; i < drawings.Count; i++)
            {
                var (cat, drawing) = drawings[i];
                var b = drawing!.Bounds;
                var w = widths[i];
                if (options.Background != PhotoBackground.Transparent)
                {
                    // A soft shadow on the floor under each cat.
                    var shadow = new RadialGradientBrush(Color.FromArgb(90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
                    shadow.Freeze();
                    dc.DrawEllipse(shadow, null, new Point(x + (w / 2), floor - (options.CatHeight * 0.01)), w * 0.45, options.CatHeight * 0.05);
                }

                // Feet on the floor: the drawing's bottom edge goes to the floor line.
                var m = Matrix.Identity;
                m.Translate(-b.X, -b.Bottom);
                if (cat.Mirror)
                {
                    m.Translate(-b.Width, 0);
                    m.Scale(-1, 1);
                }

                m.Scale(scale, scale);
                m.Translate(x, floor);
                dc.PushTransform(new MatrixTransform(m));
                dc.DrawDrawing(drawing);
                dc.Pop();

                if (options.ShowNames)
                {
                    var name = Text(cat.Name, nameSize, FontWeights.Normal, Ink(options.Background));
                    dc.DrawText(name, new Point(x + ((w - name.Width) / 2), floor + (nameSize * 0.6)));
                }

                x += w + gap;
            }
        }

        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Writes the photo as a PNG (lossless, keeps transparency).</summary>
    public static void SavePng(BitmapSource photo, string path)
    {
        ArgumentNullException.ThrowIfNull(photo);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(photo));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static Drawing? Draw(CatArtComposer composer, ArtDrawingBuilder builder, PhotoCat cat)
    {
        try
        {
            // A sleeping cat gets the game's z's, at the moment of their loop where most of them show.
            var picture = composer.PoseAsleep(CatLook.From(cat.Appearance), cat.Label, cat.Frame, composer.SleepZs?.BestFrame ?? 0, cat.Face)
                          ?? composer.Pose(CatLook.From(cat.Appearance), "idleF", 0, cat.Face);
            if (picture is null)
            {
                return null;
            }

            var d = builder.Build(picture);
            d.Freeze();
            return d.Bounds.IsEmpty ? null : d;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static void DrawBackground(DrawingContext dc, PhotoBackground background, double width, double height, double floor)
    {
        var area = new Rect(0, 0, width, height);
        Brush? sky = background switch
        {
            PhotoBackground.Studio => Gradient(Color.FromRgb(0x4A, 0x4E, 0x5A), Color.FromRgb(0x1E, 0x20, 0x26)),
            PhotoBackground.Sunset => Gradient(Color.FromRgb(0xF6, 0xB2, 0x6B), Color.FromRgb(0xB0, 0x4A, 0x5A)),
            PhotoBackground.Night => Gradient(Color.FromRgb(0x1A, 0x23, 0x4A), Color.FromRgb(0x05, 0x07, 0x14)),
            PhotoBackground.Meadow => Gradient(Color.FromRgb(0xA8, 0xD8, 0xF0), Color.FromRgb(0xE4, 0xF4, 0xFA)),
            PhotoBackground.White => Brushes.White,
            _ => null,
        };
        if (sky is null)
        {
            return;
        }

        dc.DrawRectangle(sky, null, area);
        Brush? ground = background switch
        {
            PhotoBackground.Studio => Solid(Color.FromArgb(60, 0, 0, 0)),
            PhotoBackground.Sunset => Solid(Color.FromArgb(70, 0x40, 0x10, 0x20)),
            PhotoBackground.Night => Solid(Color.FromArgb(90, 0, 0, 0)),
            PhotoBackground.Meadow => Gradient(Color.FromRgb(0x7C, 0xC0, 0x5A), Color.FromRgb(0x4E, 0x8C, 0x36)),
            _ => null,
        };
        if (ground is not null)
        {
            dc.DrawRectangle(ground, null, new Rect(0, floor - 2, width, Math.Max(0, height - floor + 2)));
        }

        if (background == PhotoBackground.Night)
        {
            // A few stars, placed the same way every time.
            var star = Solid(Color.FromArgb(200, 255, 255, 230));
            var rng = new Random(7);
            for (var i = 0; i < (int)(width * floor / 9000); i++)
            {
                dc.DrawEllipse(star, null, new Point(rng.NextDouble() * width, rng.NextDouble() * floor * 0.8), 1.2, 1.2);
            }
        }
    }

    private static SolidColorBrush Ink(PhotoBackground background) =>
        background is PhotoBackground.White or PhotoBackground.Meadow ? Solid(Color.FromRgb(0x20, 0x20, 0x20)) : Brushes.White;

    private static FormattedText Text(string text, double size, FontWeight weight, Brush ink) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            size, ink, 1.0);

    private static LinearGradientBrush Gradient(Color top, Color bottom)
    {
        var b = new LinearGradientBrush(top, bottom, 90);
        b.Freeze();
        return b;
    }

    private static SolidColorBrush Solid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
