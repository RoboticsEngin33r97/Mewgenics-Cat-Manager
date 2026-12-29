using CatManager.Core.Models;
using CatManager.GameData.Audio;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using SkiaSharp;

namespace CatManager.Skia;

/// <summary>
/// One living cat for the phone app: the idle life of <see cref="CatBehaviour"/>, drawn with <see cref="SkiaArt"/>. The
/// counterpart of the desktop's AnimatedCat control, without any user interface. Safe to use from
/// several threads: a phone draws on one of its own while the user picks another cat. Once disposed it draws nothing.
/// </summary>
public sealed class CatStage : IDisposable
{
    // A frame is recorded in about a millisecond, so only the latest are kept: a phone has less memory than a computer.
    private const int KeptFrames = 240;

    private readonly CatArtComposer _composer;
    private readonly SkiaArt _art;
    private readonly CatLook _look;
    private readonly CatBehaviour _behaviour;
    private readonly Dictionary<(string, int, CatFace), SKPicture?> _frames = [];
    private readonly Queue<(string, int, CatFace)> _order = new();
    private readonly Dictionary<int, SKPicture?> _zs = [];
    private readonly Lock _lock = new();
    private double _zTime;
    private bool _disposed;

    /// <summary>What the cat covers over its whole range of motion, so that it does not jump between animations.</summary>
    public SKRect Range { get; }

    private CatStage(CatArtComposer composer, SkiaArt art, CatLook look, CatBehaviour behaviour, SKRect range)
    {
        _composer = composer;
        _art = art;
        _look = look;
        _behaviour = behaviour;
        Range = range;
    }

    /// <summary>Prepares a cat; takes a moment, so call it off the UI thread.</summary>
    /// <param name="classIdle">The class's own idle animation (ClassInfo.IdleAnimation); null for the common one.</param>
    /// <param name="effects">The game's sounds tied to animation frames; null for none.</param>
    /// <returns>Null when the cat cannot be animated.</returns>
    public static CatStage? Create(CatArtComposer composer, SkiaArt art, CatAppearance appearance, string? classIdle, GameSoundBank? effects, Random rng)
    {
        ArgumentNullException.ThrowIfNull(composer);
        ArgumentNullException.ThrowIfNull(art);
        if (!composer.CanAnimate)
        {
            return null;
        }

        var look = CatLook.From(appearance);
        var idle = classIdle is not null && composer.Animation(classIdle + "F") is not null ? classIdle + "F" : "idleF";
        var cues = new Dictionary<string, IReadOnlyList<AnimationCue>>(StringComparer.Ordinal);
        var behaviour = new CatBehaviour(idle, l => composer.Animation(l)?.Frames, composer.Animation(idle)?.FrameRate ?? 30, rng,
            cuesOf: l => cues.TryGetValue(l, out var c) ? c : cues[l] = effects?.Cues("Cat", l) ?? []);

        var range = SKRect.Empty;
        foreach (var label in CatBehaviour.Labels.Prepend(idle).Distinct())
        {
            for (var f = 0; f < (composer.Animation(label)?.Frames ?? 0); f += 6)
            {
                using var p = Record(composer, art, look, label, f, CatFace.Normal);
                range = Union(range, p?.CullRect ?? SKRect.Empty);
                if (composer.SleepZs is { } zs && SleepZs.IsAsleep(label) && f % 12 == 0 && HeadTransform(composer, label, f) is { } head)
                {
                    for (var z = 0; z < zs.Frames; z += 10)
                    {
                        using var drawn = art.Record(new CatPicture(zs.Draw(z, SwfMatrix.Identity), []));
                        range = Union(range, drawn is null ? SKRect.Empty : head.MapRect(drawn.CullRect));
                    }
                }
            }
        }

        return range.IsEmpty ? null : new CatStage(composer, art, look, behaviour, range);
    }

    /// <summary>The animation playing now.</summary>
    public string Label
    {
        get
        {
            lock (_lock)
            {
                return _behaviour.Label;
            }
        }
    }

    /// <summary>Moves time on and returns the sounds to start now.</summary>
    public IReadOnlyList<CatSoundRequest> Advance(double seconds)
    {
        var dt = Math.Clamp(seconds, 0, 0.1); // after a pause the cat goes on where it was
        lock (_lock)
        {
            _zTime = SleepZs.IsAsleep(_behaviour.Label) ? _zTime + dt : 0;
            return _disposed ? [] : _behaviour.Advance(dt);
        }
    }

    /// <summary>A finger rests on the cat: it is petted until <see cref="StopPetting"/>. Returns the sounds to start now.</summary>
    public IReadOnlyList<CatSoundRequest> StartPetting()
    {
        lock (_lock)
        {
            return _disposed ? [] : _behaviour.StartPetting();
        }
    }

    /// <summary>The finger is lifted.</summary>
    public void StopPetting()
    {
        lock (_lock)
        {
            _behaviour.StopPetting();
        }
    }

    /// <summary>Opens the mouth for the length of a sound that has started.</summary>
    public void OpenMouth(double seconds)
    {
        lock (_lock)
        {
            _behaviour.OpenMouth(seconds);
        }
    }

    public void Draw(SKCanvas canvas, SKRect target)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        lock (_lock)
        {
            if (!_disposed)
            {
                DrawLocked(canvas, target);
            }
        }
    }

    private void DrawLocked(SKCanvas canvas, SKRect target)
    {
        canvas.Save();
        canvas.Concat(SkiaArt.Fit(Range, target));
        if (Frame() is { } cat)
        {
            canvas.DrawPicture(cat);
        }

        if (_composer.SleepZs is { Frames: > 0 } zs && SleepZs.IsAsleep(_behaviour.Label) && HeadTransform(_composer, _behaviour.Label, _behaviour.Frame) is { } head)
        {
            var z = (int)(_zTime * zs.FrameRate) % zs.Frames;
            if (!_zs.TryGetValue(z, out var picture))
            {
                _zs[z] = picture = _art.Record(new CatPicture(zs.Draw(z, SwfMatrix.Identity), []));
            }

            if (picture is not null)
            {
                canvas.Concat(head);
                canvas.DrawPicture(picture);
            }
        }

        canvas.Restore();
    }

    private SKPicture? Frame()
    {
        var key = (_behaviour.Label, _behaviour.Frame, _behaviour.Face);
        if (_frames.TryGetValue(key, out var picture))
        {
            return picture;
        }

        if (_order.Count >= KeptFrames)
        {
            _frames.Remove(_order.Dequeue(), out var oldest);
            oldest?.Dispose();
        }

        _order.Enqueue(key);
        return _frames[key] = Record(_composer, _art, _look, key.Label, key.Frame, key.Face);
    }

    private static SKPicture? Record(CatArtComposer composer, SkiaArt art, CatLook look, string label, int frame, CatFace face)
    {
        try
        {
            return composer.Pose(look, label, frame, face) is { } p ? art.Record(p) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Moves the z's to the head of the cat at this frame, scaled with the head.</summary>
    private static SKMatrix? HeadTransform(CatArtComposer composer, string label, int frame)
    {
        if (composer.HeadAt(label, frame) is not { } h)
        {
            return null;
        }

        var s = (float)Math.Sqrt(Math.Abs((h.A * h.D) - (h.B * h.C)));
        return new SKMatrix(s, 0, (float)h.Tx, 0, s, (float)h.Ty, 0, 0, 1);
    }

    private static SKRect Union(SKRect a, SKRect b) => a.IsEmpty ? b : b.IsEmpty ? a : SKRect.Union(a, b);

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            foreach (var p in _frames.Values.Concat(_zs.Values))
            {
                p?.Dispose();
            }

            _frames.Clear();
            _order.Clear();
            _zs.Clear();
        }
    }
}
