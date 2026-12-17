using System.Globalization;
using System.Text.RegularExpressions;

namespace CatManager.GameData.Audio;

/// <summary>A sound effect group of a sound file (audio/*.gon): files picked at random, pitch and volume ranges, and other groups it triggers.</summary>
public sealed record SoundGroup(string Name, IReadOnlyList<string> Files, (double Min, double Max) Pitch, (double Min, double Max) Volume, IReadOnlyList<string> ExtraEvents);

/// <summary>A sound tied to a frame of an animation: the game plays group <paramref name="Group"/> when the frame is reached.</summary>
/// <param name="Frame">Frame of the animation, counted from 0.</param>
public sealed record AnimationCue(int Frame, string Group);

/// <summary>
/// A sound file of the game such as audio/combat_sfx.gon: its folder and every sound effect group by name. The game ties
/// sounds to animations with groups named <c>Ani_&lt;Rig&gt;_&lt;animation&gt;_Frame&lt;n&gt;</c>.
/// </summary>
public sealed partial class GameSoundBank
{
    private readonly Dictionary<string, SoundGroup> _groups;

    private GameSoundBank(string folder, Dictionary<string, SoundGroup> groups)
    {
        Folder = folder;
        _groups = groups;
    }

    public string Folder { get; }

    public IReadOnlyCollection<string> GroupNames => _groups.Keys;

    public SoundGroup? Group(string name) => _groups.GetValueOrDefault(name);

    /// <summary>Parses a sound file; preprocessor lines (#include, #define … #end, #NAME) are skipped.</summary>
    public static GameSoundBank Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // The game's file writes "pitch range [.9, 1.1]" in a few groups; read it as the pitch_range it means.
        var root = GonParser.Parse(SpacedRange().Replace(CatVoiceLibrary.StripPreprocessor(text), "$1_range"), lenient: true);
        var groups = new Dictionary<string, SoundGroup>(StringComparer.Ordinal);
        Collect(root, groups, 0);
        return new GameSoundBank(root.Str("Folder") ?? "", groups);
    }

    private static void Collect(GonObject o, Dictionary<string, SoundGroup> into, int depth)
    {
        foreach (var (key, value) in o.Entries)
        {
            if (value is not GonObject g || depth > 4)
            {
                continue;
            }

            var files = g["files"] switch
            {
                GonList l => l.Items.OfType<GonScalar>().Select(s => s.Value).ToList(),
                GonScalar s => [s.Value],
                _ => null,
            };
            var extra = g["extra_events"] switch
            {
                GonList l => l.Items.OfType<GonScalar>().Select(s => s.Value).ToList(),
                GonScalar s => [s.Value],
                _ => null,
            };
            if (files is not null || extra is not null)
            {
                into.TryAdd(key, new SoundGroup(key, files ?? [], Range(g, "pitch"), Range(g, "volume"), extra ?? []));
            }
            else
            {
                Collect(g, into, depth + 1);
            }
        }
    }

    /// <summary>
    /// The sounds of an animation, in frame order. <paramref name="animation"/> is the catanis.swf label (e.g.
    /// "scratchearF"); the game's sound names drop the facing letter (F/B): Ani_Cat_scratchear_Frame19. The game counts
    /// frames from 1.
    /// </summary>
    public IReadOnlyList<AnimationCue> Cues(string rig, string animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        var name = animation.Length > 1 && animation[^1] is 'F' or 'B' ? animation[..^1] : animation;
        var prefix = $"Ani_{rig}_{name}_Frame";
        return [.. _groups.Keys
            .Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
            .Select(k => int.TryParse(k.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? new AnimationCue(Math.Max(0, n - 1), k) : null)
            .OfType<AnimationCue>()
            .OrderBy(c => c.Frame)];
    }

    /// <summary>The groups that actually sound when <paramref name="name"/> is triggered: itself if it has files, and its extra events (a few levels deep).</summary>
    public IReadOnlyList<SoundGroup> Resolve(string name)
    {
        var result = new List<SoundGroup>();
        void Walk(string n, int depth)
        {
            if (depth > 4 || !_groups.TryGetValue(n, out var g))
            {
                return;
            }

            if (g.Files.Count > 0)
            {
                result.Add(g);
            }

            foreach (var e in g.ExtraEvents)
            {
                Walk(e, depth + 1);
            }
        }

        Walk(name, 0);
        return result;
    }

    private static (double, double) Range(GonObject g, string key)
    {
        if (g[key + "_range"] is GonList l && l.Items.OfType<GonScalar>().Select(s => Num(s.Value)).ToList() is [double a, double b])
        {
            return (a, b);
        }

        return g.Str(key) is { } v && Num(v) is double x ? (x, x) : (1, 1);
    }

    [GeneratedRegex(@"\b(pitch|volume) range\b")]
    private static partial Regex SpacedRange();

    private static double? Num(string s) =>
        double.TryParse(s.Trim().TrimEnd(','), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
}
