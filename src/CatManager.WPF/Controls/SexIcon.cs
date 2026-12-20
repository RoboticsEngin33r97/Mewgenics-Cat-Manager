using System.Windows;
using System.Windows.Controls;
using CatManager.Core.Models;
using CatManager.WPF.Portraits;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Controls;

/// <summary>
/// A cat's sex as the game draws it (male, female or neutral symbol from the user's installation), the same picture
/// everywhere in the app. Falls back to the ♂ / ♀ / ⚲ text symbol when the game's art is not available. Nothing is
/// drawn when <see cref="Sex"/> is null.
/// </summary>
public sealed class SexIcon : Decorator
{
    public static readonly DependencyProperty SexProperty = DependencyProperty.Register(
        nameof(Sex), typeof(Sex?), typeof(SexIcon), new PropertyMetadata(null, (d, _) => ((SexIcon)d).Update()));

    private readonly GameIcon _icon = new() { HoverSize = 80 };

    public SexIcon()
    {
        Child = _icon;
        Width = 16;
        Height = 16;
        VerticalAlignment = VerticalAlignment.Center;
        Focusable = false;
    }

    public Sex? Sex
    {
        get => (Sex?)GetValue(SexProperty);
        set => SetValue(SexProperty, value);
    }

    private void Update()
    {
        _icon.Icon = Sex is { } s ? TraitIcons.Sex(s) : null;
        _icon.Fallback = Sex is { } f ? Formatting.SexGlyph(f) : null;
        System.Windows.Automation.AutomationProperties.SetName(this, Sex is { } n ? Formatting.Sex(n) : "");
    }
}
