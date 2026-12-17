using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Controls;

/// <summary>
/// A cat's face that blinks now and then (the game's closed-eye parts), for lists, cards and the family tree. Shows
/// <see cref="Source"/>; with <see cref="Appearance"/> set and animation on, the eyes close briefly at random times.
/// All portraits share one timer.
/// </summary>
public sealed class CatPortrait : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(CatPortrait), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(
        nameof(Appearance), typeof(CatAppearance), typeof(CatPortrait), new PropertyMetadata(null, (d, _) => ((CatPortrait)d)._closed = null));

    private const double BlinkLength = 0.13;
    private static readonly List<WeakReference<CatPortrait>> Live = [];
    private static readonly Random Rng = new();
    private static DispatcherTimer? _timer;

    private ImageSource? _closed;
    private bool _loadingClosed;
    private double _untilBlink = 2 + (Rng.NextDouble() * 6);
    private double _blinkLeft;

    public CatPortrait()
    {
        Loaded += (_, _) => Register(this);
        Unloaded += (_, _) => Unregister(this);
    }

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public CatAppearance? Appearance
    {
        get => (CatAppearance?)GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    private static void Register(CatPortrait p)
    {
        if (App.Services?.GetService<SettingsService>() is not { Current.AnimateCats: true })
        {
            return;
        }

        Live.Add(new WeakReference<CatPortrait>(p));
        if (_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
            _timer.Tick += (_, _) => Tick(0.05);
        }

        _timer.Start();
    }

    private static void Unregister(CatPortrait p)
    {
        Live.RemoveAll(w => !w.TryGetTarget(out var t) || ReferenceEquals(t, p));
        if (Live.Count == 0)
        {
            _timer?.Stop();
        }
    }

    private static void Tick(double seconds)
    {
        if (App.Services?.GetService<SettingsService>() is not { Current.AnimateCats: true })
        {
            return;
        }

        foreach (var w in Live.ToList())
        {
            if (w.TryGetTarget(out var p))
            {
                p.Advance(seconds);
            }
        }
    }

    private void Advance(double seconds)
    {
        if (_blinkLeft > 0)
        {
            _blinkLeft -= seconds;
            if (_blinkLeft <= 0)
            {
                InvalidateVisual();
            }

            return;
        }

        _untilBlink -= seconds;
        if (_untilBlink > 0)
        {
            return;
        }

        _untilBlink = 2.5 + (Rng.NextDouble() * 6);
        if (_closed is null)
        {
            LoadClosed();
            return;
        }

        _blinkLeft = BlinkLength;
        InvalidateVisual();
    }

    private async void LoadClosed()
    {
        if (_loadingClosed || Appearance is not { } a || App.Services?.GetService<PortraitService>() is not { } portraits)
        {
            return;
        }

        _loadingClosed = true;
        try
        {
            _closed = await portraits.GetAsync(a, wholeBody: false, CatFace.EyesClosed);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            _closed = null;
        }
        finally
        {
            _loadingClosed = false;
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var image = _blinkLeft > 0 && _closed is not null ? _closed : Source;
        var size = RenderSize;
        if (image is null || image.Width <= 0 || image.Height <= 0 || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // Both pictures are drawn in the same frame as the open-eyed one, so the blink does not shift the face.
        var basis = Source is { Width: > 0, Height: > 0 } s ? s : image;
        var scale = Math.Min(size.Width / basis.Width, size.Height / basis.Height);
        var w = image.Width * scale;
        var h = image.Height * scale;
        drawingContext.DrawImage(image, new Rect((size.Width - w) / 2, (size.Height - h) / 2, w, h));
    }
}
