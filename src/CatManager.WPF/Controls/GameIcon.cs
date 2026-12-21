using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CatManager.WPF.Portraits;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Controls;

/// <summary>
/// A game icon (ability, passive, disorder, status, collar or sex) drawn from the user's installation; empty when the
/// game has none. Hovering shows it larger at the mouse, with its title and description.
/// </summary>
public sealed class GameIcon : FrameworkElement
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(IconRef), typeof(GameIcon), new PropertyMetadata(null, (d, _) => ((GameIcon)d).Load()));

    /// <summary>Height of the enlarged icon shown on hover.</summary>
    public static readonly DependencyProperty HoverSizeProperty = DependencyProperty.Register(
        nameof(HoverSize), typeof(double), typeof(GameIcon), new PropertyMetadata(150.0));

    /// <summary>Text drawn instead when the game has no picture (e.g. a sex symbol when the game is not installed).</summary>
    public static readonly DependencyProperty FallbackProperty = DependencyProperty.Register(
        nameof(Fallback), typeof(string), typeof(GameIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>False: no enlarged picture on hover (the element around it has its own tooltip, e.g. a map node).</summary>
    public static readonly DependencyProperty ShowHoverProperty = DependencyProperty.Register(
        nameof(ShowHover), typeof(bool), typeof(GameIcon), new PropertyMetadata(true));

    public bool ShowHover
    {
        get => (bool)GetValue(ShowHoverProperty);
        set => SetValue(ShowHoverProperty, value);
    }

    private ImageSource? _image;
    private int _generation;

    public GameIcon()
    {
        Loaded += (_, _) => Load();
        ToolTipService.SetInitialShowDelay(this, 150);
        ToolTipService.SetShowDuration(this, 60000);
        ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Mouse);
    }

    /// <summary>True once the game's picture is drawn.</summary>
    public bool HasImage => _image is not null;

    /// <summary>Raised when the picture has loaded or been cleared.</summary>
    public event EventHandler? ImageChanged;

    public IconRef? Icon
    {
        get => (IconRef?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string? Fallback
    {
        get => (string?)GetValue(FallbackProperty);
        set => SetValue(FallbackProperty, value);
    }

    public double HoverSize
    {
        get => (double)GetValue(HoverSizeProperty);
        set => SetValue(HoverSizeProperty, value);
    }

    private async void Load()
    {
        var generation = ++_generation;
        _image = null;
        ToolTip = null;
        InvalidateVisual();
        if (!IsLoaded || Icon is not { } icon || App.Services?.GetService<GameIconService>() is not { } service)
        {
            return;
        }

        var image = await service.GetAsync(icon);
        if (generation == _generation)
        {
            _image = image;
            ToolTip = image is null || !ShowHover ? null : Hover(image, icon);
            InvalidateVisual();
            ImageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The icon at a larger size with its title and description, shown at the mouse.</summary>
    private ToolTip Hover(ImageSource image, IconRef icon)
    {
        var panel = new StackPanel { MaxWidth = 340, Margin = new Thickness(4) };
        var size = HoverSize;
        var aspect = image.Height > 0 ? image.Width / image.Height : 1;
        panel.Children.Add(new Image
        {
            Source = image,
            Height = size,
            Width = Math.Min(320, size * aspect),
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6),
        });
        if (!string.IsNullOrWhiteSpace(icon.Title))
        {
            panel.Children.Add(new TextBlock { Text = icon.Title, FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center });
        }

        if (!string.IsNullOrWhiteSpace(icon.Description))
        {
            panel.Children.Add(new TextBlock { Text = icon.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        }

        return new ToolTip { Content = panel };
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var size = RenderSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // Transparent hit area, so hovering anywhere on the icon shows it.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        if (_image is not { Width: > 0, Height: > 0 } image)
        {
            if (!string.IsNullOrEmpty(Fallback))
            {
                var text = new FormattedText(Fallback, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Symbol"), size.Height * 0.8, Brushes.Gainsboro, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                drawingContext.DrawText(text, new Point((size.Width - text.Width) / 2, (size.Height - text.Height) / 2));
            }

            return;
        }

        var scale = Math.Min(size.Width / image.Width, size.Height / image.Height);
        var w = image.Width * scale;
        var h = image.Height * scale;
        drawingContext.DrawImage(image, new Rect((size.Width - w) / 2, (size.Height - h) / 2, w, h));
    }
}
