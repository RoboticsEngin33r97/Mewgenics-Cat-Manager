using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace CatManager.Phone;

/// <summary>The few colours of the app, dark like the desktop.</summary>
internal static class Look
{
    public static readonly SKColor BackSkia = new(0x20, 0x24, 0x2C);
    public static readonly Color Back = Color.FromRgb(0x20, 0x24, 0x2C);
    public static readonly Color Card = Color.FromRgb(0x2B, 0x30, 0x3A);
    public static readonly Color Text = Color.FromRgb(0xF1, 0xF1, 0xF1);
    public static readonly Color Muted = Color.FromRgb(0xA9, 0xB1, 0xBD);
    public static readonly Color Accent = Color.FromRgb(0xF2, 0xB8, 0x4B);
    public static readonly Color Good = Color.FromRgb(0x7B, 0xD0, 0x88);
    public static readonly Color Bad = Color.FromRgb(0xF0, 0x7F, 0x7F);

    public static Label Label(string text, double size = 14, Color? colour = null, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        TextColor = colour ?? Text,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
    };
}

/// <summary>
/// Shows a picture straight from memory. Deliberately not an Image: Android's image loader may keep its own copies on
/// disk, and the game's art must never lie there unencrypted.
/// </summary>
internal sealed partial class ArtView : SKCanvasView
{
    private Func<SKPicture?>? _make;
    private SKPicture? _picture;

    /// <summary>A light tile behind icons whose art is black lines.</summary>
    public SKColor? Tile { get; init; }

    /// <summary>Draws what <paramref name="make"/> returns; it runs in the background, and an older request is dropped.</summary>
    public async void Show(Func<SKPicture?>? make)
    {
        _make = make;
        _picture = null;
        InvalidateSurface();
        if (make is null)
        {
            return;
        }

        var picture = await Task.Run(make);
        if (ReferenceEquals(make, _make))
        {
            _picture = picture;
            InvalidateSurface();
        }
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var canvas = e.Surface.Canvas;
        canvas.Clear();
        if (_picture is not { } picture)
        {
            return;
        }

        var box = SKRect.Create(e.Info.Width, e.Info.Height);
        var margin = box.Width * 0.03f;
        if (Tile is { } tile)
        {
            using var paint = new SKPaint { Color = tile, IsAntialias = true };
            canvas.DrawRoundRect(box, box.Width * 0.15f, box.Width * 0.15f, paint);
            margin = box.Width * 0.1f;
        }

        box.Inflate(-margin, -margin);
        canvas.Concat(Skia.SkiaArt.Fit(picture.CullRect, box));
        canvas.DrawPicture(picture);
    }
}
