using System.Windows;
using System.Windows.Media;
using CatManager.WPF.Portraits;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Controls;

/// <summary>A game icon (ability, passive, disorder or status) drawn from the user's installation; empty when the game has none.</summary>
public sealed class GameIcon : FrameworkElement
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(IconRef), typeof(GameIcon), new PropertyMetadata(null, (d, _) => ((GameIcon)d).Load()));

    private ImageSource? _image;
    private int _generation;

    public GameIcon() => Loaded += (_, _) => Load();

    public IconRef? Icon
    {
        get => (IconRef?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    private async void Load()
    {
        var generation = ++_generation;
        _image = null;
        InvalidateVisual();
        if (!IsLoaded || Icon is not { } icon || App.Services?.GetService<GameIconService>() is not { } service)
        {
            return;
        }

        var image = await service.GetAsync(icon);
        if (generation == _generation)
        {
            _image = image;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var size = RenderSize;
        if (_image is not { Width: > 0, Height: > 0 } image || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        var scale = Math.Min(size.Width / image.Width, size.Height / image.Height);
        var w = image.Width * scale;
        var h = image.Height * scale;
        drawingContext.DrawImage(image, new Rect((size.Width - w) / 2, (size.Height - h) / 2, w, h));
    }
}
