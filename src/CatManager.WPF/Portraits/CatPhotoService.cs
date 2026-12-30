using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.GameData.Imaging;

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
/// on one floor, and rendered to a bitmap. Saving writes a PNG of that photo, or an animated GIF of the poses, never the game's own files.
/// </summary>
public sealed class CatPhotoService(PortraitService portraits)
{
    /// <summary>Most frames in a GIF: about ten seconds at the game's speed, and a bound on memory.</summary>
    public const int MaxGifFrames = 300;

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
        var zFrame = composer.SleepZs?.BestFrame ?? 0;
        var drawings = await Task.Run(() => cats.Select(c => (Cat: c, Drawing: Draw(composer, builder, c, zFrame))).Where(x => x.Drawing is not null).ToList());
        return drawings.Count == 0 ? null : Bitmap(Scene([.. drawings.Select(d => (d.Cat, d.Drawing!, d.Drawing!.Bounds))], options));
    }

    /// <summary>
    /// The cats playing their poses' animations from the start, at the game's speed, as whole pictures (background,
    /// caption and names included), one per GIF frame. Each cat plays its own animation (a shorter one starts over while a
    /// longer one finishes); it lasts as long as the longest, up to <see cref="MaxGifFrames"/> frames. Every frame has the
    /// same layout, so a cat that jumps moves in the picture. The live preview plays these pictures and the GIF is
    /// rendered from them, so both show the same. Drawing runs in the background; await it on the UI thread.
    /// </summary>
    /// <returns>Null when the game's art is unavailable or no cat could be drawn.</returns>
    public async Task<PhotoAnimation?> PrepareAnimationAsync(IReadOnlyList<PhotoCat> cats, PhotoOptions options,
        IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(cats);
        ArgumentNullException.ThrowIfNull(options);
        if (cats.Count == 0 || await portraits.ComposerAsync() is not { CanAnimate: true } composer)
        {
            return null;
        }

        // Each cat's animation length; frames step through them so none is shorter than browsers show a GIF frame.
        var lengths = cats.Select(c => Math.Max(1, composer.Animation(c.Label)?.Frames ?? 1)).ToList();
        var rate = cats.Select(c => composer.Animation(c.Label)?.FrameRate).FirstOrDefault(r => r is > 0) ?? 30;
        var step = GifEncoder.StepFor(rate);
        var count = Math.Clamp((lengths.Max() + step - 1) / step, 1, MaxGifFrames);
        var builder = portraits.Builder;
        return await Task.Run(() =>
        {
            var frames = new List<(PhotoCat Cat, Drawing? Drawing)[]>(count);
            for (var j = 0; j < count; j++)
            {
                cancel.ThrowIfCancellationRequested();
                var a = j * step;
                frames.Add([.. cats.Select((c, i) => (c, Draw(composer, builder, c with { Frame = a % lengths[i] }, a)))]);
                progress?.Report(0.5 * (j + 1) / count);
            }

            // One fixed layout: each cat's bounds over all its frames.
            var keep = Enumerable.Range(0, cats.Count).Where(i => frames.Any(f => f[i].Drawing is not null)).ToList();
            if (keep.Count == 0)
            {
                return null;
            }

            var bounds = keep.ToDictionary(i => i, i => frames.Select(f => f[i].Drawing).OfType<Drawing>()
                .Aggregate(Rect.Empty, (r, d) => Rect.Union(r, d.Bounds)));
            var scenes = new List<Drawing>(count);
            int width = 0, height = 0;
            for (var j = 0; j < count; j++)
            {
                cancel.ThrowIfCancellationRequested();
                (var scene, width, height) = Scene([.. keep.Select(i => (frames[j][i].Cat, frames[j][i].Drawing ?? new DrawingGroup(), bounds[i]))], options);
                scenes.Add(scene);
                progress?.Report(0.5 + (0.5 * (j + 1) / count));
            }

            return new PhotoAnimation(scenes, width, height, GifEncoder.Delays(count, step, rate));
        }, cancel);
    }

    /// <summary>Writes an animated GIF of the cats' poses (<see cref="PrepareAnimationAsync"/>). Call on the UI thread.</summary>
    /// <returns>Width, height and frame count of the GIF; null when the game's art is unavailable or no cat could be drawn.</returns>
    public async Task<(int Width, int Height, int Frames)?> SaveGifAsync(IReadOnlyList<PhotoCat> cats, PhotoOptions options, string path,
        IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var drawing = progress is null ? null : new Progress<double>(p => progress.Report(0.4 * p));
        if (await PrepareAnimationAsync(cats, options, drawing, cancel) is not { } animation)
        {
            return null;
        }

        // Frames are rendered to pixels on the UI thread, then encoded in the background.
        var pixels = new List<byte[]>(animation.Frames.Count);
        for (var j = 0; j < animation.Frames.Count; j++)
        {
            cancel.ThrowIfCancellationRequested();
            var bitmap = new FormatConvertedBitmap(Bitmap((animation.Frames[j], animation.Width, animation.Height)), PixelFormats.Bgra32, null, 0);
            var buffer = new byte[animation.Width * animation.Height * 4];
            bitmap.CopyPixels(buffer, animation.Width * 4, 0);
            pixels.Add(buffer);
            progress?.Report(0.4 + (0.4 * (j + 1) / animation.Frames.Count));
            if (j % 8 == 7)
            {
                await Task.Yield(); // keep the window responsive between frames
            }
        }

        await Task.Run(() =>
        {
            using var file = File.Create(path);
            GifEncoder.Write(file, animation.Width, animation.Height, [.. pixels.Select((p, j) => new GifFrame(p, animation.Delays[j]))]);
        }, cancel);
        progress?.Report(1);
        return (animation.Width, animation.Height, animation.Frames.Count);
    }

    /// <summary>Renders a whole picture to a bitmap of its size.</summary>
    private static RenderTargetBitmap Bitmap((Drawing Drawing, int Width, int Height) scene)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawDrawing(scene.Drawing);
        }

        var bitmap = new RenderTargetBitmap(scene.Width, scene.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// Lays the cats out side by side on one floor: the whole picture as a frozen drawing from (0, 0) to its size, so it
    /// can be built in the background. <c>Bounds</c> is the area each cat is laid out by: its drawing's own bounds for a
    /// photo, or the union over all frames for an animation.
    /// </summary>
    private static (Drawing Drawing, int Width, int Height) Scene(List<(PhotoCat Cat, Drawing Drawing, Rect Bounds)> drawings, PhotoOptions options)
    {
        var tallest = drawings.Max(d => d.Bounds.Height);
        var scale = options.CatHeight / tallest;
        var gap = options.CatHeight * 0.12;
        var margin = options.CatHeight * 0.18;
        var nameSize = Math.Max(12, options.CatHeight * 0.075);
        var captionSize = Math.Max(16, options.CatHeight * 0.11);
        var hasCaption = !string.IsNullOrWhiteSpace(options.Caption);
        var top = margin + (hasCaption ? captionSize * 1.6 : 0);
        var floor = top + options.CatHeight;
        var widths = drawings.Select(d => d.Bounds.Width * scale).ToList();
        var width = Math.Ceiling((margin * 2) + widths.Sum() + (gap * (drawings.Count - 1)));
        var height = Math.Ceiling(floor + (options.ShowNames ? nameSize * 2.4 : 0) + margin);
        width = Math.Max(width, options.CatHeight * 0.9);

        var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, width, height)) };
        using (var dc = group.Open())
        {
            // The whole canvas, so the drawing's bounds are the picture's even with a transparent background.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
            DrawBackground(dc, options.Background, width, height, floor);
            if (hasCaption)
            {
                var caption = Text(options.Caption!.Trim(), captionSize, FontWeights.SemiBold, Ink(options.Background));
                var room = width - margin;
                if (caption.Width > room)
                {
                    caption.SetFontSize(captionSize * room / caption.Width); // a long name over few cats stays inside the picture
                }

                dc.DrawText(caption, new Point((width - caption.Width) / 2, margin * 0.8));
            }

            var x = (width - widths.Sum() - (gap * (drawings.Count - 1))) / 2;
            for (var i = 0; i < drawings.Count; i++)
            {
                var (cat, drawing, b) = drawings[i];
                var w = widths[i];
                if (options.Background != PhotoBackground.Transparent)
                {
                    // A soft shadow on the floor under each cat.
                    var shadow = new RadialGradientBrush(Color.FromArgb(90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
                    shadow.Freeze();
                    dc.DrawEllipse(shadow, null, new Point(x + (w / 2), floor - (options.CatHeight * 0.01)), w * 0.45, options.CatHeight * 0.05);
                }

                // Feet on the floor: the bottom edge of the layout bounds goes to the floor line.
                var m = Matrix.Identity;
                m.Translate(-b.X, -b.Bottom);
                if (cat.Mirror)
                {
                    m.Translate(-b.Width, 0);
                    m.Scale(-1, 1);
                }

                m.Scale(scale, scale);
                m.Translate(x, floor);
                var transform = new MatrixTransform(m);
                transform.Freeze();
                dc.PushTransform(transform);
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

        group.Freeze();
        return (group, (int)width, (int)height);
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

    /// <summary>One cat in its pose; <paramref name="zFrame"/> is the frame of a sleeping cat's z's, which loop on their own clock.</summary>
    private static Drawing? Draw(CatArtComposer composer, ArtDrawingBuilder builder, PhotoCat cat, int zFrame)
    {
        try
        {
            var picture = composer.PoseAsleep(CatLook.From(cat.Appearance), cat.Label, cat.Frame, zFrame, cat.Face)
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

/// <summary>
/// An animated photo: whole pictures (frozen drawings from (0, 0) to <see cref="Width"/> × <see cref="Height"/>), one per
/// GIF frame, and how long each shows in hundredths of a second. Played live by the Photo Studio preview, written by
/// <see cref="CatPhotoService.SaveGifAsync"/>.
/// </summary>
public sealed record PhotoAnimation(IReadOnlyList<Drawing> Frames, int Width, int Height, int[] Delays)
{
    /// <summary>One loop, in hundredths of a second.</summary>
    public int DurationCentiseconds { get; } = Delays.Sum();

    /// <summary>The frame showing <paramref name="seconds"/> into the animation, looping, with the GIF's own delays.</summary>
    public int FrameAt(double seconds)
    {
        if (Frames.Count <= 1 || DurationCentiseconds <= 0)
        {
            return 0;
        }

        var t = seconds * 100 % DurationCentiseconds;
        for (var i = 0; i < Delays.Length; i++)
        {
            t -= Delays[i];
            if (t < 0)
            {
                return i;
            }
        }

        return Frames.Count - 1;
    }
}
