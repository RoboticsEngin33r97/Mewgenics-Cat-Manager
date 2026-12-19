using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using CatManager.WPF.Portraits;

namespace CatManager.WPF.Controls;

/// <summary>
/// Plays a <see cref="PhotoAnimation"/> live, like the animated cat in Cat Details: on every screen refresh it shows the
/// frame for the time that has passed, drawn from the game's art as vectors (no GIF is made or decoded). The frames and
/// their timing are the ones the GIF is written from, so the preview shows what will be saved. Scaled to fit, centred.
/// </summary>
public sealed class PhotoAnimationView : FrameworkElement
{
    public static readonly DependencyProperty AnimationProperty = DependencyProperty.Register(
        nameof(Animation), typeof(PhotoAnimation), typeof(PhotoAnimationView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, _) => ((PhotoAnimationView)d).Restart()));

    private readonly Stopwatch _clock = new();
    private bool _subscribed;
    private int _shown = -1;

    public PhotoAnimationView()
    {
        Loaded += (_, _) => Restart();
        Unloaded += (_, _) => Stop();
        IsVisibleChanged += (_, _) => Restart();
    }

    /// <summary>The animation to play; null shows nothing.</summary>
    public PhotoAnimation? Animation
    {
        get => (PhotoAnimation?)GetValue(AnimationProperty);
        set => SetValue(AnimationProperty, value);
    }

    private void Restart()
    {
        Stop();
        _shown = -1;
        InvalidateVisual();
        if (IsLoaded && IsVisible && Animation is { Frames.Count: > 0 })
        {
            _clock.Restart();
            CompositionTarget.Rendering += OnRendering;
            _subscribed = true;
        }
    }

    private void Stop()
    {
        if (_subscribed)
        {
            CompositionTarget.Rendering -= OnRendering;
            _subscribed = false;
        }

        _clock.Stop();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (Animation is { } a && a.FrameAt(_clock.Elapsed.TotalSeconds) is var frame && frame != _shown)
        {
            _shown = frame;
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Animation is not { } a)
        {
            return default;
        }

        // As big as the picture, smaller when the space is smaller (keeping its shape).
        var scale = Math.Min(1, Math.Min(availableSize.Width / a.Width, availableSize.Height / a.Height));
        return new Size(a.Width * scale, a.Height * scale);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Animation is not { Frames.Count: > 0 } a || RenderSize.Width <= 0 || RenderSize.Height <= 0)
        {
            return;
        }

        var frame = a.Frames[Math.Clamp(_shown < 0 ? 0 : _shown, 0, a.Frames.Count - 1)];
        var scale = Math.Min(RenderSize.Width / a.Width, RenderSize.Height / a.Height);
        var x = (RenderSize.Width - (a.Width * scale)) / 2;
        var y = (RenderSize.Height - (a.Height * scale)) / 2;
        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        drawingContext.DrawDrawing(frame);
        drawingContext.Pop();
    }
}
