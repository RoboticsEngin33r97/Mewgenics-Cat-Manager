using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CatManager.WPF.Controls;

/// <summary>
/// A whole cat that lives: the game's own house animations (swfs/catanis.swf) drawn with the cat's parts, blinking,
/// meowing with its own voice and pitch (mouth open while it sounds) and purring while it kneads or sleeps. Holding the
/// left mouse button pets it. Falls back to <see cref="Fallback"/> when the animations or the art are unavailable or animation is off.
/// </summary>
public sealed class AnimatedCat : FrameworkElement
{
    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(
        nameof(Appearance), typeof(CatAppearance), typeof(AnimatedCat), new PropertyMetadata(null, (d, _) => ((AnimatedCat)d).Reset()));

    public static readonly DependencyProperty IdleAnimationProperty = DependencyProperty.Register(
        nameof(IdleAnimation), typeof(string), typeof(AnimatedCat), new PropertyMetadata(null, (d, _) => ((AnimatedCat)d).Reset()));

    public static readonly DependencyProperty FallbackProperty = DependencyProperty.Register(
        nameof(Fallback), typeof(ImageSource), typeof(AnimatedCat), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Drawn standing still (whole body) when the cat is not animated: a dead cat, or animation switched off. Used when no <see cref="Fallback"/> is given.</summary>
    public static readonly DependencyProperty StillAppearanceProperty = DependencyProperty.Register(
        nameof(StillAppearance), typeof(CatAppearance), typeof(AnimatedCat), new PropertyMetadata(null, (d, _) => ((AnimatedCat)d).Reset()));

    /// <summary>A dead cat: the still picture lies in the game's "play dead" pose.</summary>
    public static readonly DependencyProperty DeadProperty = DependencyProperty.Register(
        nameof(Dead), typeof(bool), typeof(AnimatedCat), new PropertyMetadata(false, (d, _) => ((AnimatedCat)d).Reset()));

    public static readonly DependencyProperty SoundProperty = DependencyProperty.Register(
        nameof(Sound), typeof(bool), typeof(AnimatedCat), new PropertyMetadata(true, (d, e) => ((AnimatedCat)d)._behaviour?.Sounds = (bool)e.NewValue));

    private static readonly DependencyPropertyKey IsAnimatingKey = DependencyProperty.RegisterReadOnly(
        nameof(IsAnimating), typeof(bool), typeof(AnimatedCat), new PropertyMetadata(false));

    public static readonly DependencyProperty IsAnimatingProperty = IsAnimatingKey.DependencyProperty;

    private readonly ConcurrentDictionary<(string Label, int Frame, CatFace Face), Drawing?> _frames = new();
    private readonly Stopwatch _clock = new();
    private CatArtComposer? _composer;
    private CatLook? _look;
    private CatBehaviour? _behaviour;
    private Rect _viewport;
    private Drawing? _current;
    private int _generation;
    private bool _subscribed;
    private ImageSource? _still;
    private readonly ConcurrentDictionary<int, Drawing?> _zFrames = new();
    private readonly ConcurrentDictionary<(string Label, int Frame), CatManager.GameData.Swf.SwfMatrix?> _heads = new();
    private double _zTime;
    private Drawing? _zCurrent;
    private Matrix _zAt;

    public CatAppearance? StillAppearance
    {
        get => (CatAppearance?)GetValue(StillAppearanceProperty);
        set => SetValue(StillAppearanceProperty, value);
    }

    public bool Dead
    {
        get => (bool)GetValue(DeadProperty);
        set => SetValue(DeadProperty, value);
    }

    public AnimatedCat()
    {
        Loaded += (_, _) => Reset();
        Unloaded += (_, _) => Stop();
        Cursor = Cursors.Hand;
    }

    public CatAppearance? Appearance
    {
        get => (CatAppearance?)GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    /// <summary>The idle animation of the cat's class (e.g. "TankIdle"); null for the plain house idle.</summary>
    public string? IdleAnimation
    {
        get => (string?)GetValue(IdleAnimationProperty);
        set => SetValue(IdleAnimationProperty, value);
    }

    public ImageSource? Fallback
    {
        get => (ImageSource?)GetValue(FallbackProperty);
        set => SetValue(FallbackProperty, value);
    }

    /// <summary>False: the cat moves but makes no sound.</summary>
    public bool Sound
    {
        get => (bool)GetValue(SoundProperty);
        set => SetValue(SoundProperty, value);
    }

    /// <summary>True once the animation is running (false while it loads, or when unavailable or switched off).</summary>
    public bool IsAnimating => (bool)GetValue(IsAnimatingProperty);

    private static IServiceProvider? Services => App.Services;

    private void Reset()
    {
        Stop();
        _behaviour = null;
        _current = null;
        _frames.Clear();
        _zCurrent = null;
        _zFrames.Clear();
        _heads.Clear();
        SetValue(IsAnimatingKey, false);
        InvalidateVisual();
        _still = null;
        if (IsLoaded && Fallback is null && (StillAppearance ?? Appearance) is { } still && Services?.GetService<PortraitService>() is { } stillPortraits)
        {
            _ = LoadStillAsync(stillPortraits, still, ++_generation);
        }

        if (!IsLoaded || Appearance is not { } appearance || Services?.GetService<PortraitService>() is not { } portraits
            || Services.GetService<SettingsService>() is not { } settings || !settings.Current.AnimateCats)
        {
            return;
        }

        _ = StartAsync(portraits, appearance, IdleAnimation, ++_generation);
    }

    private async Task LoadStillAsync(PortraitService portraits, CatAppearance appearance, int generation)
    {
        var image = await portraits.GetAsync(appearance, wholeBody: true, CatManager.GameData.CatArt.CatFace.Normal, Dead);
        if (generation == _generation)
        {
            _still = image;
            InvalidateVisual();
        }
    }

    private async Task StartAsync(PortraitService portraits, CatAppearance appearance, string? classIdle, int generation)
    {
        var composer = await portraits.ComposerAsync();
        if (composer is not { CanAnimate: true } || generation != _generation)
        {
            return;
        }

        var look = CatLook.From(appearance);
        var idle = classIdle is not null && composer.Animation(classIdle + "F") is not null ? classIdle + "F" : "idleF";
        var rate = composer.Animation(idle)?.FrameRate ?? 30;
        // The game's own sounds tied to animation frames (scratching an ear, kneading, cleaning, ...), from audio/combat_sfx.gon.
        var bank = Services?.GetService<CatVoiceService>() is { } voices ? await voices.EffectsAsync() : null;
        if (generation != _generation)
        {
            return;
        }

        var cues = new Dictionary<string, IReadOnlyList<CatManager.GameData.Audio.AnimationCue>>(StringComparer.Ordinal);
        IReadOnlyList<CatManager.GameData.Audio.AnimationCue> CuesOf(string label) =>
            cues.TryGetValue(label, out var c) ? c : cues[label] = bank?.Cues("Cat", label) ?? [];
        var behaviour = new CatBehaviour(idle, l => composer.Animation(l)?.Frames, rate, new Random(), cuesOf: CuesOf) { Sounds = Sound };
        var builder = portraits.Builder;

        // One frame for the cat's whole range of motion, so it does not jump in its box between animations.
        var labels = CatBehaviour.Labels.Prepend(idle).Distinct().ToList();
        var viewport = await Task.Run(() =>
        {
            var union = Rect.Empty;
            foreach (var label in labels)
            {
                var frames = composer.Animation(label)?.Frames ?? 0;
                for (var f = 0; f < frames; f += 6)
                {
                    if (Build(composer, builder, look, label, f, CatFace.Normal) is { } d)
                    {
                        _frames.TryAdd((label, f, CatFace.Normal), d);
                        union.Union(d.Bounds);
                    }
                }
            }

            // Room above the head for the z's a sleeping cat floats, as the game draws them.
            if (composer.SleepZs is { } zs)
            {
                foreach (var label in labels.Where(SleepZs.IsAsleep))
                {
                    for (var f = 0; f < (composer.Animation(label)?.Frames ?? 0); f += 12)
                    {
                        for (var z = 0; z < zs.Frames; z += 10)
                        {
                            if (ZDrawing(builder, zs, z) is { } d && HeadTransform(composer, label, f) is { } at)
                            {
                                var r = d.Bounds;
                                r.Transform(at);
                                union.Union(r);
                            }
                        }
                    }
                }
            }

            return union;
        });
        if (generation != _generation || viewport.IsEmpty)
        {
            return;
        }

        _composer = composer;
        _look = look;
        _behaviour = behaviour;
        _viewport = viewport;
        SetValue(IsAnimatingKey, true);
        Start();
    }

    private static Drawing? Build(CatArtComposer composer, ArtDrawingBuilder builder, CatLook look, string label, int frame, CatFace face)
    {
        try
        {
            if (composer.Pose(look, label, frame, face) is not { } picture)
            {
                return null;
            }

            var d = builder.Build(picture);
            d.Freeze();
            return d;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private void Start()
    {
        if (_behaviour is null || _subscribed)
        {
            return;
        }

        _clock.Restart();
        CompositionTarget.Rendering += OnRendering;
        _subscribed = true;
    }

    private void Stop()
    {
        _generation++;
        if (_subscribed)
        {
            CompositionTarget.Rendering -= OnRendering;
            _subscribed = false;
            Services?.GetService<CatVoiceService>()?.StopAll();
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_behaviour is not { } b || _composer is null || _look is null)
        {
            return;
        }

        if (Services?.GetService<SettingsService>() is { Current.AnimateCats: false })
        {
            Reset();
            return;
        }

        var dt = Math.Min(_clock.Elapsed.TotalSeconds, 0.1);
        _clock.Restart();
        PlaySounds(b.Advance(dt));
        Show(b);
        ShowZs(b, dt);
    }

    private void Show(CatBehaviour b)
    {
        var key = (b.Label, b.Frame, b.Face);
        if (!_frames.TryGetValue(key, out var drawing))
        {
            drawing = Build(_composer!, Services!.GetRequiredService<PortraitService>().Builder, _look!, b.Label, b.Frame, b.Face);
            _frames[key] = drawing;
        }

        if (drawing is not null && !ReferenceEquals(drawing, _current))
        {
            _current = drawing;
            InvalidateVisual();
        }
    }


    /// <summary>The game's z's over a sleeping cat: their own loop runs on its own clock while the cat sleeps.</summary>
    private void ShowZs(CatBehaviour b, double dt)
    {
        Drawing? drawing = null;
        if (_composer?.SleepZs is { } zs && SleepZs.IsAsleep(b.Label) && HeadTransform(_composer, b.Label, b.Frame) is { } at)
        {
            _zTime += dt;
            drawing = ZDrawing(Services!.GetRequiredService<PortraitService>().Builder, zs, (int)(_zTime * zs.FrameRate) % zs.Frames);
            _zAt = at;
        }
        else
        {
            _zTime = 0;
        }

        if (!ReferenceEquals(drawing, _zCurrent))
        {
            _zCurrent = drawing;
            InvalidateVisual();
        }
    }

    /// <summary>The z's at one frame of their loop, around a head at the origin with the game's head size.</summary>
    private Drawing? ZDrawing(ArtDrawingBuilder builder, SleepZs zs, int frame) => _zFrames.GetOrAdd(frame, f =>
    {
        var d = builder.Build(new CatPicture(zs.Draw(f, CatManager.GameData.Swf.SwfMatrix.Identity), []));
        d.Freeze();
        return d;
    });

    /// <summary>Moves the z's to the head of the cat at this frame, scaled with the head.</summary>
    private Matrix? HeadTransform(CatArtComposer composer, string label, int frame)
    {
        if (_heads.GetOrAdd((label, frame), k => composer.HeadAt(k.Label, k.Frame)) is not { } h)
        {
            return null;
        }

        var s = Math.Sqrt(Math.Abs((h.A * h.D) - (h.B * h.C)));
        return new Matrix(s, 0, 0, s, h.Tx, h.Ty);
    }
    private void PlaySounds(IReadOnlyList<CatSoundRequest> sounds)
    {
        if (sounds.Count == 0 || Appearance is not { } appearance || Services?.GetService<CatVoiceService>() is not { } voice)
        {
            return;
        }

        foreach (var s in sounds)
        {
            _ = s.IsEffect ? voice.PlayEffectAsync(s.Group) : PlayAsync(voice, appearance, s, _generation);
        }
    }

    private async Task PlayAsync(CatVoiceService voice, CatAppearance appearance, CatSoundRequest sound, int generation)
    {
        var seconds = await voice.PlayAsync(appearance, sound.Group);
        if (seconds is double s && sound.OpenMouth && generation == _generation)
        {
            _behaviour?.OpenMouth(s);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_behaviour is { } b)
        {
            PlaySounds(b.StartPetting());
            e.Handled = true;

            // Captured, so that letting go outside the cat counts too; without the capture there is nothing to wait for.
            if (!CaptureMouse())
            {
                b.StopPetting();
            }
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    /// <summary>The button was released, or the window lost the mouse (e.g. Alt+Tab).</summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _behaviour?.StopPetting();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var size = RenderSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        // Transparent hit area so the whole box can be clicked.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        if (_current is not null && !_viewport.IsEmpty)
        {
            var scale = Math.Min(size.Width / _viewport.Width, size.Height / _viewport.Height);
            var x = ((size.Width - (_viewport.Width * scale)) / 2) - (_viewport.X * scale);
            var y = ((size.Height - (_viewport.Height * scale)) / 2) - (_viewport.Y * scale);
            drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
            drawingContext.DrawDrawing(_current);
            if (_zCurrent is not null)
            {
                drawingContext.PushTransform(new MatrixTransform(_zAt));
                drawingContext.DrawDrawing(_zCurrent);
                drawingContext.Pop();
            }

            drawingContext.Pop();
        }
        else if ((Fallback ?? _still) is { } image && image.Width > 0 && image.Height > 0)
        {
            var scale = Math.Min(size.Width / image.Width, size.Height / image.Height);
            var w = image.Width * scale;
            var h = image.Height * scale;
            drawingContext.DrawImage(image, new Rect((size.Width - w) / 2, (size.Height - h) / 2, w, h));
        }
    }
}
