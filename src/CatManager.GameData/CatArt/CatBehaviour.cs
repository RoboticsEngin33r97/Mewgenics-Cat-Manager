namespace CatManager.GameData.CatArt;

/// <summary>A sound the cat makes now: a group of its voice (Normal, Happy, Purr, ...) or, with <paramref name="IsEffect"/>, an effect group of the game's sound file tied to the animation frame (scratching, kneading, ...).</summary>
/// <param name="OpenMouth">Open the mouth while the sound plays (meows, not purring).</param>
public sealed record CatSoundRequest(string Group, bool OpenMouth, bool IsEffect = false);

/// <summary>Timings of the idle life. The game's own timings are in its code, not its data, so these are estimates.</summary>
/// <param name="IdleSeconds">Time in the idle loop before an activity.</param>
/// <param name="MeowSeconds">Time between meows.</param>
/// <param name="BlinkSeconds">Time between blinks.</param>
/// <param name="BlinkLength">How long the eyes stay closed.</param>
/// <param name="HappyShare">Share of meows from the Happy group (the rest are Normal).</param>
public sealed record CatBehaviourTiming(
    (double Min, double Max) IdleSeconds,
    (double Min, double Max) MeowSeconds,
    (double Min, double Max) BlinkSeconds,
    double BlinkLength,
    double HappyShare)
{
    public static CatBehaviourTiming Default { get; } = new((7, 16), (6, 18), (2.5, 6), 0.12, 0.3);
}

/// <summary>
/// The idle life of one cat: which animation of catanis.swf plays, its frame, the face (blinks, open mouth) and when to
/// make a sound. The animations and voice groups are the game's; when they happen is estimated
/// (<see cref="CatBehaviourTiming"/>). Advance it with the elapsed time; it is not thread-safe.
/// </summary>
public sealed class CatBehaviour
{
    /// <summary>
    /// House activities (catanis.swf, and the house rig of 2d_catanis.swf for "house:" labels): the animations played in turn (a step may loop), and the
    /// sound started with each step. Which sound goes with which animation is an estimate.
    /// </summary>
    public static IReadOnlyList<CatActivity> Activities { get; } =
    [
        new("kneadF", [new("kneadF", 1, 2, "Purr")]),
        new("cleanF", [new("cleanF", 1, 1, null)]),
        new("scratchearF", [new("scratchearF", 1, 1, null)]),
        new("tailwagF", [new("tailwagF", 1, 2, null)]),
        new("sleep", [new("sleepStartF", 1, 1, null), new("sleepLoopF", 2, 4, "Purr"), new("sleepEndF", 1, 1, null), new("toidleF", 1, 1, null)]),
        // The house rig's roll onto the back, paws up, and back to its feet, purring (2d_catanis.swf FlatCat "playfulRoll").
        new("roll", [new(CatArtComposer.HousePrefix + "playfulRoll", 1, 1, "Purr")]),

    ];

    /// <summary>The game's own animation of a cat being petted (catanis2.swf), looped while the cat is held.</summary>
    public const string PettingLabel = "beingPetF";

    /// <summary>One stroke of <see cref="PettingLabel"/>: its clip is the same 66 frames three times, and one more frame.</summary>
    public const int StrokeFrames = 66;

    /// <summary>The voice group heard while the cat is petted, started anew with each round of the clip (ESTIMATED).</summary>
    public const string PettingSound = "Purr";

    /// <summary>Played instead when the game files at hand lack <see cref="PettingLabel"/> (a phone's older copy).</summary>
    public static CatActivity Petted { get; } = new("petted", [new("chuckleF", 1, 1, "Happy")]);

    /// <summary>Every animation a cat may play besides its idle.</summary>
    public static IReadOnlyList<string> Labels { get; } =
        [.. Activities.Append(Petted).SelectMany(a => a.Steps).Select(s => s.Label).Append(PettingLabel).Distinct()];

    private readonly Func<string, int?> _frames;
    private readonly Random _rng;
    private readonly CatBehaviourTiming _timing;
    private readonly List<CatActivity> _activities;
    private readonly Queue<(string Label, string? Sound)> _steps = new();
    private double _frameClock;
    private double _untilActivity;
    private double _untilMeow;
    private double _untilBlink;
    private double _blinkLeft;
    private double _mouthLeft;
    private readonly Func<string, IReadOnlyList<Audio.AnimationCue>>? _cues;
    private int _cueFrom = -1;
    private bool _held;
    private int _petUntil;

    /// <param name="idleLabel">The idle animation (e.g. "idleF", or the class's own, "TankIdleF").</param>
    /// <param name="framesOf">Frame count of an animation label; null when the game has no such animation.</param>
    /// <param name="frameRate">Frames per second of the animations.</param>
    /// <param name="cuesOf">The game's sounds tied to frames of an animation (audio/combat_sfx.gon Ani_Cat_*); null for none.</param>
    public CatBehaviour(string idleLabel, Func<string, int?> framesOf, double frameRate, Random rng, CatBehaviourTiming? timing = null,
        Func<string, IReadOnlyList<Audio.AnimationCue>>? cuesOf = null)
    {
        _cues = cuesOf;
        ArgumentNullException.ThrowIfNull(framesOf);
        ArgumentNullException.ThrowIfNull(rng);
        _frames = framesOf;
        _rng = rng;
        _timing = timing ?? CatBehaviourTiming.Default;
        FrameRate = frameRate > 0 ? frameRate : 30;
        IdleLabel = framesOf(idleLabel) is > 0 ? idleLabel : "idleF";
        _activities = [.. Activities.Where(a => a.Steps.Where(s => s.Label != "toidleF").All(s => framesOf(s.Label) is > 0))];
        Label = IdleLabel;
        _untilActivity = Next(_timing.IdleSeconds);
        _untilMeow = Next(_timing.MeowSeconds);
        _untilBlink = Next(_timing.BlinkSeconds);
    }

    public string IdleLabel { get; }
    public double FrameRate { get; }

    /// <summary>The animation playing now.</summary>
    public string Label { get; private set; }

    /// <summary>The frame of <see cref="Label"/> to show.</summary>
    public int Frame { get; private set; }

    public CatFace Face => (_blinkLeft > 0 ? CatFace.EyesClosed : CatFace.Normal) | (_mouthLeft > 0 ? CatFace.MouthOpen : CatFace.Normal);

    /// <summary>False: meows and purrs are not requested (animation only).</summary>
    public bool Sounds { get; set; } = true;

    /// <summary>False: the effect sounds tied to animation frames (scratching, kneading, ...) are not requested.</summary>
    public bool Effects { get; set; } = true;

    /// <summary>Moves time on and returns the sounds to start now.</summary>
    public IReadOnlyList<CatSoundRequest> Advance(double seconds)
    {
        var sounds = new List<CatSoundRequest>();
        if (seconds <= 0)
        {
            return sounds;
        }

        _blinkLeft = Math.Max(0, _blinkLeft - seconds);
        _mouthLeft = Math.Max(0, _mouthLeft - seconds);

        _untilBlink -= seconds;
        if (_untilBlink <= 0)
        {
            _blinkLeft = _timing.BlinkLength;
            _untilBlink = Next(_timing.BlinkSeconds);
        }

        // Frames: the idle loops; an activity plays its steps in turn and then returns to idle.
        _frameClock += seconds * FrameRate;
        var length = Label == PettingLabel && !_held ? _petUntil : Math.Max(1, _frames(Label) ?? 1);
        while (_frameClock >= length)
        {
            _frameClock -= length;
            if (Label == PettingLabel && _held)
            {
                _cueFrom = -1;
                AddSound(PettingSound, sounds);
                continue;
            }

            if (Label == IdleLabel)
            {
                _frameClock %= length;
                _cueFrom = -1;
                break;
            }

            if (!NextStep(sounds))
            {
                Label = IdleLabel;
                _cueFrom = -1;
                _frameClock = 0;
                _untilActivity = Next(_timing.IdleSeconds);
                break;
            }

            length = Math.Max(1, _frames(Label) ?? 1);
        }

        if (Label == IdleLabel)
        {
            _untilActivity -= seconds;
            if (_untilActivity <= 0 && _activities.Count > 0)
            {
                Start(_activities[_rng.Next(_activities.Count)], sounds);
            }
        }

        Frame = Math.Min((int)_frameClock, Math.Max(0, (_frames(Label) ?? 1) - 1));

        // The game's frame-tied sounds of this animation between the last frame shown and this one.
        if (_cues is not null)
        {
            foreach (var cue in _cues(Label))
            {
                if (cue.Frame > _cueFrom && cue.Frame <= Frame && Effects)
                {
                    sounds.Add(new CatSoundRequest(cue.Group, false, IsEffect: true));
                }
            }

            _cueFrom = Frame;
        }

        // Meows only while idling, not during an activity with its own sound.
        _untilMeow -= seconds;
        if (_untilMeow <= 0)
        {
            _untilMeow = Next(_timing.MeowSeconds);
            if (Sounds && Label == IdleLabel)
            {
                sounds.Add(new CatSoundRequest(_rng.NextDouble() < _timing.HappyShare ? "Happy" : "Normal", true));
            }
        }

        return sounds;
    }

    /// <summary>True while an activity (not the idle loop) plays.</summary>
    public bool Busy => Label != IdleLabel;

    /// <summary>
    /// The user begins to pet the cat: it leaves what it is doing and is petted until <see cref="StopPetting"/>. Returns the
    /// sounds to start now.
    /// </summary>
    public IReadOnlyList<CatSoundRequest> StartPetting()
    {
        if (_frames(PettingLabel) is not > 0)
        {
            return Busy ? [] : Play(Petted);
        }

        var sounds = new List<CatSoundRequest>();
        _held = true;
        if (Label != PettingLabel)
        {
            _steps.Clear();
            Label = PettingLabel;
            _frameClock = 0;
            _cueFrom = -1;
            Frame = 0;
            AddSound(PettingSound, sounds);
        }

        return sounds;
    }

    /// <summary>The user lets go: the stroke is finished, at least one, and the cat returns to its idle.</summary>
    public void StopPetting()
    {
        if (_held)
        {
            _held = false;
            _petUntil = Math.Min(((int)(_frameClock / StrokeFrames) + 1) * StrokeFrames, Math.Max(1, _frames(PettingLabel) ?? 1));
        }
    }

    /// <summary>Starts an activity now; returns its sounds.</summary>
    public IReadOnlyList<CatSoundRequest> Play(CatActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        var sounds = new List<CatSoundRequest>();
        if (activity.Steps.Any(s => _frames(s.Label) is > 0))
        {
            Start(activity, sounds);
        }

        return sounds;
    }

    /// <summary>Opens the mouth for the length of a sound that has started.</summary>
    public void OpenMouth(double seconds) => _mouthLeft = Math.Max(_mouthLeft, seconds);

    private void Start(CatActivity activity, List<CatSoundRequest> sounds)
    {
        _held = false;
        _steps.Clear();
        foreach (var step in activity.Steps.Where(s => _frames(s.Label) is > 0))
        {
            var times = step.MinTimes + _rng.Next(Math.Max(1, step.MaxTimes - step.MinTimes + 1));
            for (var i = 0; i < times; i++)
            {
                _steps.Enqueue((step.Label, step.Sound));
            }
        }

        _frameClock = 0;
        if (!NextStep(sounds))
        {
            Label = IdleLabel;
        }

        Frame = 0;
    }

    private bool NextStep(List<CatSoundRequest> sounds)
    {
        if (!_steps.TryDequeue(out var step))
        {
            return false;
        }

        Label = step.Label;
        _cueFrom = -1;
        AddSound(step.Sound, sounds);
        return true;
    }

    private void AddSound(string? group, List<CatSoundRequest> sounds)
    {
        if (Sounds && group is not null)
        {
            sounds.Add(new CatSoundRequest(group, group is "Normal" or "Happy" or "Sad" or "Angry"));
        }
    }

    private double Next((double Min, double Max) range) => range.Min + (_rng.NextDouble() * (range.Max - range.Min));
}

/// <summary>One animation of an activity, played <c>MinTimes</c>…<c>MaxTimes</c> times; the sound starts with each play.</summary>
public sealed record CatActivityStep(string Label, int MinTimes, int MaxTimes, string? Sound);

/// <summary>A house activity: animations in order.</summary>
public sealed record CatActivity(string Name, IReadOnlyList<CatActivityStep> Steps);
