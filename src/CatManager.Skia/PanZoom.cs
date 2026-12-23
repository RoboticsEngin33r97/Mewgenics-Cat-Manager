using SkiaSharp;

namespace CatManager.Skia;

/// <summary>Moves and scales a large drawing with one or two fingers, and tells a tap from a drag. All in screen pixels.</summary>
public sealed class PanZoom
{
    private readonly Dictionary<long, SKPoint> _fingers = [];
    private SKPoint _start;
    private bool _moved;

    /// <summary>How far a finger may slip and still tap.</summary>
    public float TapSlop { get; init; } = 24;

    public SKSize Content { get; private set; }
    public SKSize View { get; private set; }
    public float MinScale { get; private set; } = 0.1f;
    public float MaxScale { get; private set; } = 4;
    public float Scale { get; private set; } = 1;
    public SKPoint Offset { get; private set; }

    public SKMatrix Matrix => new(Scale, 0, Offset.X, 0, Scale, Offset.Y, 0, 0, 1);

    public SKPoint ToContent(SKPoint p) => new((p.X - Offset.X) / Scale, (p.Y - Offset.Y) / Scale);

    /// <summary>The scale at which everything is visible.</summary>
    public float FitScale => Content.IsEmpty || View.IsEmpty ? 1 : Math.Min(View.Width / Content.Width, View.Height / Content.Height);

    /// <param name="maxScale">Closest zoom; the farthest shows everything, or this whole range when the drawing is small.</param>
    public void Resize(SKSize content, SKSize view, float maxScale)
    {
        Content = content;
        View = view;
        MaxScale = maxScale;
        MinScale = Math.Min(FitScale, maxScale / 4);
        SetScale(Scale);
        Clamp();
    }

    /// <summary>Puts a point of the drawing in the middle of the screen.</summary>
    public void Centre(SKPoint content, float scale)
    {
        SetScale(scale);
        Offset = new((View.Width / 2) - (content.X * Scale), (View.Height / 2) - (content.Y * Scale));
        Clamp();
    }

    /// <summary>Moves so that a point of the drawing is at a point of the screen.</summary>
    public void Pin(SKPoint content, SKPoint screen)
    {
        Offset = new(screen.X - (content.X * Scale), screen.Y - (content.Y * Scale));
        Clamp();
    }

    public void Down(long finger, SKPoint at)
    {
        _moved = _fingers.Count > 0; // a second finger: no longer a tap
        _start = at;
        _fingers[finger] = at;
    }

    /// <returns>True when the picture moved.</returns>
    public bool Move(long finger, SKPoint at)
    {
        if (!_fingers.TryGetValue(finger, out var before))
        {
            return false;
        }

        if (!_moved && SKPoint.Distance(_start, at) < TapSlop)
        {
            return false;
        }

        _moved = true;
        if (_fingers.Count == 1)
        {
            Offset += at - before;
        }
        else
        {
            // What was between the two fingers stays between them.
            var other = _fingers.First(f => f.Key != finger).Value;
            var held = ToContent(Middle(before, other));
            var was = SKPoint.Distance(before, other);
            SetScale(Scale * (was > 1 ? SKPoint.Distance(at, other) / was : 1));
            var now = Middle(at, other);
            Offset = new(now.X - (held.X * Scale), now.Y - (held.Y * Scale));
        }

        _fingers[finger] = at;
        Clamp();
        return true;
    }

    /// <returns>The tapped point of the drawing; null when it was a drag or a pinch.</returns>
    public SKPoint? Up(long finger, SKPoint at)
    {
        var tap = _fingers.Remove(finger) && !_moved && _fingers.Count == 0;
        return tap ? ToContent(at) : null;
    }

    /// <summary>The system took the touch away.</summary>
    public void Cancel() => _fingers.Clear();

    private static SKPoint Middle(SKPoint a, SKPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private void SetScale(float scale) => Scale = Math.Clamp(scale, MinScale, Math.Max(MinScale, MaxScale));

    /// <summary>A drawing smaller than the screen is centred; a larger one can be moved until its edge is in the middle.</summary>
    private void Clamp() => Offset = new(Along(Offset.X, Content.Width * Scale, View.Width), Along(Offset.Y, Content.Height * Scale, View.Height));

    private static float Along(float offset, float content, float view) =>
        content <= view ? (view - content) / 2 : Math.Clamp(offset, (view / 2) - content, view / 2);
}
