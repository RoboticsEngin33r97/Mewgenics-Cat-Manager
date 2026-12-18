using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CatManager.Core.Models;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Controls;

/// <summary>
/// A small still picture of a cat's face, for drop-down lists. Set <see cref="Cat"/>; the face is drawn from the game's
/// art in memory by <see cref="PortraitService"/>, which caches by look, so a list only draws the rows it shows. A dead
/// cat has its eyes closed and the game's tombstone in the corner. A cat without a picture (no game data, or an id such as "(none)") shows a neutral cat icon.
/// </summary>
public sealed class CatThumbnail : Grid
{
    public static readonly DependencyProperty CatProperty = DependencyProperty.Register(
        nameof(Cat), typeof(CatId?), typeof(CatThumbnail), new PropertyMetadata(null, (d, _) => ((CatThumbnail)d).Load()));

    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly Image _grave = new() { Width = 12, Height = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -4, -2) };
    private readonly TextBlock _fallback = new()
    {
        Text = "",
        FontSize = 14,
        Opacity = 0.4,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private int _version;

    public CatThumbnail()
    {
        Width = 26;
        Height = 26;
        _fallback.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        Children.Add(_fallback);
        Children.Add(_image);
        Children.Add(_grave);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
    }

    public CatId? Cat
    {
        get => (CatId?)GetValue(CatProperty);
        set => SetValue(CatProperty, value);
    }

    private async void Load()
    {
        var version = ++_version;
        _image.Source = null;
        _grave.Source = null;
        _fallback.Visibility = Visibility.Visible;
        if (Cat is not { } id
            || App.Services?.GetService<ColonyService>()?.Colony is not { } colony
            || !colony.Cats.TryGetValue(id, out var cat)
            || App.Services.GetService<PortraitService>() is not { } portraits)
        {
            return;
        }

        try
        {
            var image = await portraits.GetAsync(cat, wholeBody: false);
            if (version == _version && image is not null)
            {
                _image.Source = image;
                _fallback.Visibility = Visibility.Collapsed;
            }

            // A dead cat: the game's tombstone in the corner.
            if (PortraitService.IsDead(cat) && App.Services.GetService<GameIconService>() is { } icons
                && await icons.GetAsync(TraitIcons.Tombstone) is { } grave && version == _version)
            {
                _grave.Source = grave;
            }
        }
        catch (InvalidOperationException)
        {
            // Pictures are optional; the icon stays.
        }
    }
}
