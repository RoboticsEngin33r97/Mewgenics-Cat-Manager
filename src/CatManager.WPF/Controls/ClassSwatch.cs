using System.Windows;
using System.Windows.Controls;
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

            var info = Find(idOrName);
            var brush = Make(info);
            Cache[idOrName] = brush;
            return brush;
        }
    }

    /// <summary>The class with this id or display name; null when unknown or before the game data is loaded.</summary>
    public static ClassInfo? Find(string? idOrName) =>
        string.IsNullOrWhiteSpace(idOrName) || App.Services?.GetService<GameCatalogService>()?.Current is not { } catalog ? null
            : catalog.Classes.FirstOrDefault(c => string.Equals(c.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                                                 || string.Equals(c.Name, idOrName, StringComparison.OrdinalIgnoreCase));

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

/// <summary>
/// A class's collar as the game draws it (ui.swf ClassCollar), shown before a class name; hovering shows it larger.
/// Falls back to a swatch in the class colour when the game has no collar for the class, and is empty when neither
/// is known.
/// </summary>
public sealed class ClassSwatch : Decorator
{
    public static readonly DependencyProperty ClassProperty = DependencyProperty.Register(
        nameof(Class), typeof(string), typeof(ClassSwatch), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ClassSwatch)d).Update()));

    private static readonly Pen Outline = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)), 1));
    private readonly GameIcon _collar = new() { HoverSize = 130 };

    public ClassSwatch()
    {
        Width = 20;
        Height = 20;
        VerticalAlignment = VerticalAlignment.Center;
        Child = _collar;
        _collar.ImageChanged += (_, _) => InvalidateVisual();
        Loaded += (_, _) => Update();
    }

    /// <summary>Class id or display name.</summary>
    public string? Class
    {
        get => (string?)GetValue(ClassProperty);
        set => SetValue(ClassProperty, value);
    }

    private void Update()
    {
        var info = ClassColors.Find(Class);
        var catalog = App.Services?.GetService<GameCatalogService>()?.Current;
        _collar.Icon = info is null ? null : Portraits.TraitIcons.Collar(catalog, info.Id);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        // The swatch shows until the collar is drawn over it, and stays for a class the game has no collar for.
        if (_collar.HasImage || ClassColors.For(Class) is not { } brush || RenderSize.Width <= 4)
        {
            return;
        }

        var r = new Rect(3.5, 3.5, RenderSize.Width - 7, RenderSize.Height - 7);
        drawingContext.DrawRoundedRectangle(brush, Outline, r, 3, 3);
    }

    private static Pen Freeze(Pen pen)
    {
        pen.Freeze();
        return pen;
    }
}
