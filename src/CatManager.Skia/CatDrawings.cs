using System.Collections.Concurrent;
using System.Globalization;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using SkiaSharp;

namespace CatManager.Skia;

/// <summary>The still pictures of the phone app: faces for the list, dead cats, and icons. Kept in memory only. Thread-safe.</summary>
public sealed class CatDrawings
{
    private readonly GameIconLibrary _icons;
    private readonly ConcurrentDictionary<object, SKPicture?> _made = new();
    private readonly ConcurrentDictionary<CatLook, SKImage?> _images = new();

    private CatDrawings(CatArtComposer composer, GameIconLibrary icons)
    {
        Composer = composer;
        _icons = icons;
        HasFrames = icons.ItemBox() is not null;
    }

    public CatArtComposer Composer { get; }
    public SkiaArt Art { get; } = new();

    /// <summary>False when the phone has not yet got swfs/ui.swf: icons are then bare black lines and need a light tile.</summary>
    public bool HasFrames { get; }

    /// <summary>The light ground behind art made of black lines.</summary>
    public static SKColor Tile { get; } = new(0xD8, 0xD4, 0xC8);

    /// <summary>Takes seconds: call it off the UI thread.</summary>
    public static CatDrawings Load(GpakArchive gpak) => new(CatArtComposer.Load(gpak), GameIconLibrary.Load(gpak));

    /// <summary>The cat's face, as in the desktop's registry.</summary>
    public SKPicture? Face(CatAppearance appearance)
    {
        var look = CatLook.From(appearance);
        return Make(("face", look), () => Composer.Face(look));
    }

    /// <summary>The face as a small image, for the family tree, which shows a hundred at once.</summary>
    public SKImage? FaceImage(CatAppearance appearance) => _images.GetOrAdd(CatLook.From(appearance), _ =>
    {
        const int size = 192;
        if (Face(appearance) is not { } picture)
        {
            return null;
        }

        using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear();
            canvas.Concat(SkiaArt.Fit(picture.CullRect, SKRect.Create(2, 2, size - 4, size - 4)));
            canvas.DrawPicture(picture);
        }

        return SKImage.FromBitmap(bitmap);
    });

    /// <summary>A dead cat lying still: the last frame of the game's own animation; the plain body without it.</summary>
    public SKPicture? Lying(CatAppearance appearance)
    {
        var look = CatLook.From(appearance);
        return Make(("lying", look), () => (Composer.Animation("deadF") is { Frames: > 0 } a ? Composer.Pose(look, "deadF", a.Frames - 1) : null) ?? Composer.Body(look));
    }

    /// <summary>Whether the boss portraits are among the game's files.</summary>
    public bool HasPortraits => _icons.Has(GameIconKind.Portrait, "PyrophinaPortrait");

    /// <summary>An icon of a line on the cat's sheet; null when the game's files on the phone have none.</summary>
    public SKPicture? Icon(SheetIcon icon, CatAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(icon);
        if (icon.Frame != IconFrame.Box)
        {
            return Make(icon, () => _icons.DrawFramed(icon.Kind, icon.Name, icon.Frame, Colour(icon.Tint)) is { } node ? new CatPicture(node, []) : null);
        }

        var look = icon.Kind == GameIconKind.Mutation ? CatLook.From(appearance) with { Worn = null } : null;
        return _made.GetOrAdd((icon, look), _ =>
        {
            var content = Make((icon with { Frame = IconFrame.None, Tint = null }, look), () => look is not null ? Composer.PartPicture(look, Enum.Parse<BodyPartSlot>(icon.Name))
                : icon.Name.Split(':') is [var slot, var frame] ? Composer.ItemPicture(slot, int.Parse(frame, CultureInfo.InvariantCulture)) : null);
            var box = Make(("box", icon.Tint), () => _icons.ItemBox(Colour(icon.Tint)) is { } node ? new CatPicture(node, []) : null);
            return content is null || box is null || box.CullRect.IsEmpty || content.CullRect.IsEmpty ? content : Boxed(content, box);
        });
    }

    /// <summary>The picture inside the box, whose own frame takes about a tenth of its width on each side.</summary>
    private static SKPicture Boxed(SKPicture content, SKPicture box)
    {
        var inner = box.CullRect;
        inner.Inflate(-inner.Width * 0.13f, -inner.Height * 0.13f);
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(box.CullRect);
        using var ground = new SKPaint { Color = Tile, IsAntialias = true };
        canvas.DrawRect(inner, ground);
        canvas.DrawPicture(box);
        canvas.Concat(SkiaArt.Fit(content.CullRect, inner));
        canvas.DrawPicture(content);
        return recorder.EndRecording();
    }

    private static SwfColor? Colour(string? hex) =>
        hex is ['#', ..] and { Length: 7 } && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? new SwfColor((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255) : null;

    private SKPicture? Make(object key, Func<CatPicture?> compose) => _made.GetOrAdd(key, _ =>
    {
        try
        {
            return compose() is { } p ? Art.Record(p) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    });
}
