namespace CatManager.GameData.CatArt;

/// <summary>A pose for a cat photo: an animation of the game's catanis.swf and the moment of it that is shown.</summary>
/// <param name="Label">The animation label, or <see cref="PhotoPoses.ClassStance"/> for the cat's own class idle.</param>
/// <param name="Name">What the pose is called in the app.</param>
/// <param name="Moment">Default moment of the animation, 0 (first frame) to 1 (last frame).</param>
public sealed record PhotoPose(string Label, string Name, double Moment);

/// <summary>The poses the photo studio offers: the game's own house, emote and battle animations, frozen at one frame.</summary>
public static class PhotoPoses
{
    /// <summary>Stands for the cat's class idle (e.g. "TankIdleF"); falls back to the house idle.</summary>
    public const string ClassStance = "@class";

    public static IReadOnlyList<PhotoPose> All { get; } =
    [
        new("idleF", "Standing", 0),
        new(ClassStance, "Class stance", 0.3),
        new("proudF", "Proud", 0.6),
        new("prouderF", "Very proud", 0.6),
        new("celebrateF", "Celebrating", 0.5),
        new(CatArtComposer.GoodResult, "Event: good result", 0),
        new(CatArtComposer.VeryGoodResult, "Event: very good result", 0),
        new("flexF", "Flexing", 0.6),
        new("thumbsupF", "Thumbs up", 0.6),
        new("sitAndSmileF", "Sit and smile", 0.5),
        new("chuckleF", "Laughing", 0.4),
        new("tailwagF", "Tail wag", 0.3),
        new("kneadF", "Kneading", 0.3),
        new("cleanF", "Grooming", 0.4),
        new("scratchearF", "Scratching an ear", 0.4),
        new("sleepLoopF", "Sleeping", 0.3),
        new("thinkingF", "Thinking", 0.6),
        new("prayF", "Praying", 0.5),
        new("meditateF", "Meditating", 0.5),
        new("dramaticpointF", "Dramatic point", 0.6),
        new("showclawsF", "Showing claws", 0.6),
        new("blockF", "On guard", 0.6),
        new("angryF", "Angry", 0.5),
        new("scaredReactionF", "Scared", 0.5),
        new("tauntwiggleF", "Taunting", 0.4),
        new("howlF", "Howling", 0.5),
        new("duckF", "Ducking", 0.5),
        new("deadF", "Playing dead", 1),
    ];

    /// <summary>The poses the installed game has animations for (the class stance is always offered).</summary>
    public static IReadOnlyList<PhotoPose> Available(Func<string, int?> framesOf)
    {
        ArgumentNullException.ThrowIfNull(framesOf);
        return [.. All.Where(p => p.Label == ClassStance || framesOf(p.Label) is > 0)];
    }

    /// <summary>The animation label of a pose for a cat with this class idle (e.g. "TankIdle"; null for none).</summary>
    public static string LabelFor(PhotoPose pose, string? classIdle, Func<string, int?> framesOf)
    {
        ArgumentNullException.ThrowIfNull(pose);
        ArgumentNullException.ThrowIfNull(framesOf);
        if (pose.Label != ClassStance)
        {
            return pose.Label;
        }

        return classIdle is not null && framesOf(classIdle + "F") is > 0 ? classIdle + "F" : "idleF";
    }

    /// <summary>The frame shown at <paramref name="moment"/> (0–1) of an animation with <paramref name="frames"/> frames.</summary>
    public static int Frame(double moment, int frames) =>
        frames <= 1 ? 0 : (int)Math.Round(Math.Clamp(moment, 0, 1) * (frames - 1));
}
