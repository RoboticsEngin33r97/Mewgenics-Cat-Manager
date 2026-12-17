using System.Windows;
using System.Windows.Media;
using CatManager.Core.GameData;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Controls;

/// <summary>
/// The colours of the game's classes: each class's palette row in textures/palette.png (classes.gon graphics.palette),
/// the same colour as its collar. The Jester, whose palette lists every class, is a gradient of them.
/// </summary>
public static class ClassColors
{
    private static readonly Dictionary<string, Brush?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The class's brush, found by class id or name; null when the class or its colour is unknown.</summary>
    public static Brush? For(string? idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName) || App.Services?.GetService<GameCatalogService>()?.Current is not { } catalog)
        {
            return null;
        }

        lock (Cache)
        {
            if (Cache.TryGetValue(idOrName, out var cached))
            {
                return cached;
            }

            var info = catalog.Classes.FirstOrDefault(c => string.Equals(c.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                                                           || string.Equals(c.Name, idOrName, StringComparison.OrdinalIgnoreCase));
            var brush = Make(info);
            Cache[idOrName] = brush;
            return brush;
        }
    }

    /// <summary>The class colour as a WPF colour (the first, for the Jester); null when unknown.</summary>
    public static Color? ColorOf(ClassInfo? info) =>
        info?.Colors is [var first, ..] && ColorConverter.ConvertFromString(first) is Color c ? c : null;

    private static Brush? Make(ClassInfo? info)
    {
        var colors = (info?.Colors ?? []).Select(ColorConverter.ConvertFromString).OfType<Color>().ToList();
        Brush? brush = colors.Count switch
        {
            0 => null,
            1 => new SolidColorBrush(colors[0]),
            _ => new LinearGradientBrush(new GradientStopCollection(colors.Select((c, i) => new GradientStop(c, i / (double)(colors.Count - 1)))), 0),
        };
        brush?.Freeze();
        return brush;
    }
}

/// <summary>A small swatch in a class's colour (like its collar), shown before a class name. Empty when the colour is unknown.</summary>
public sealed class ClassSwatch : FrameworkElement
{
    public static readonly DependencyProperty ClassProperty = DependencyProperty.Register(
        nameof(Class), typeof(string), typeof(ClassSwatch), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen Outline = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)), 1));

    public ClassSwatch()
    {
        Width = 12;
        Height = 12;
        VerticalAlignment = VerticalAlignment.Center;
        ToolTip = "Class colour from the game (its palette row, as on its collar)";
    }

    /// <summary>Class id or display name.</summary>
    public string? Class
    {
        get => (string?)GetValue(ClassProperty);
        set => SetValue(ClassProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (ClassColors.For(Class) is not { } brush || RenderSize.Width <= 1)
        {
            return;
        }

        var r = new Rect(0.5, 0.5, RenderSize.Width - 1, RenderSize.Height - 1);
        drawingContext.DrawRoundedRectangle(brush, Outline, r, 3, 3);
    }

    private static Pen Freeze(Pen pen)
    {
        pen.Freeze();
        return pen;
    }
}
