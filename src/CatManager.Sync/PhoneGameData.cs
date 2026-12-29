using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.GameData.CatArt;

namespace CatManager.Sync;

/// <summary>
/// Which files of the game the phone gets: the game's text data, the art cats are drawn and animated with, the ability
/// icons with their frames, the boss portraits, and the sounds the colony's cats make in the app (not their fight and death cries). Nothing else of the 5 GB package is offered or served.
/// </summary>
public static class PhoneGameData
{
    private static readonly string[] Art =
    [
        "swfs/catparts.swf", "swfs/catanis.swf", "swfs/catanis2.swf", "swfs/2d_catanis.swf", "swfs/familytree.swf", "swfs/ability_icons.swf", "swfs/ui.swf", "swfs/portraits.swf", "textures/palette.png",
    ];

    /// <summary>The steps of everything a cat does by itself or when petted.</summary>
    private static readonly (string Label, string? Sound)[] Steps =
        [.. CatBehaviour.Activities.Append(CatBehaviour.Petted).SelectMany(a => a.Steps).Select(s => (s.Label, s.Sound)), (CatBehaviour.PettingLabel, CatBehaviour.PettingSound)];

    /// <summary>The voice groups <see cref="CatBehaviour"/> asks for: the meows of an idle cat and the sounds of its activities.</summary>
    private static readonly HashSet<string> VoiceGroups = new(Steps.Select(s => s.Sound).OfType<string>().Concat(["Normal", "Happy"]), StringComparer.OrdinalIgnoreCase);

    /// <summary>The entries the phone needs for cats with these voices, by name, with their sizes.</summary>
    public static IReadOnlyDictionary<string, long> Select(GpakArchive gpak, IEnumerable<string> voices)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        ArgumentNullException.ThrowIfNull(voices);
        var names = new HashSet<string>(StringComparer.Ordinal);
        names.UnionWith(gpak.EntryNames.Where(n => n.StartsWith("data/", StringComparison.Ordinal)
            && (n.EndsWith(".gon", StringComparison.Ordinal) || n.EndsWith(".csv", StringComparison.Ordinal))));
        names.UnionWith(Art);

        // Path Guide reads who waits in the boss and miniboss levels.
        names.UnionWith(gpak.EntryNames.Where(n => n.StartsWith("levels/", StringComparison.Ordinal) && n.EndsWith(".lvl", StringComparison.Ordinal)
            && (n.Contains("/boss/", StringComparison.Ordinal) || n.Contains("/miniboss/", StringComparison.Ordinal))));

        var library = new CatVoiceLibrary(gpak);
        foreach (var voice in voices.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (library.Voice(voice) is not { } v)
            {
                continue;
            }

            names.Add(CatVoiceLibrary.Root + voice + ".gon");
            names.UnionWith(v.Groups.Values.Where(g => VoiceGroups.Contains(g.Name)).SelectMany(g => g.Files).Select(f => SoundEntry(v.Folder, f)));
        }

        if (library.Effects is { } bank)
        {
            names.Add(CatVoiceLibrary.EffectsFile);
            names.UnionWith(Steps.SelectMany(s => bank.Cues("Cat", s.Label)).Select(c => c.Group)
                .Concat(bank.GroupNames.Where(n => n.StartsWith("Ani_Cat_", StringComparison.Ordinal) && n.Contains("Idle_Frame", StringComparison.OrdinalIgnoreCase)))
                .SelectMany(bank.Resolve).SelectMany(g => g.Files).Select(f => SoundEntry(bank.Folder, f)));
        }

        return names.Where(gpak.Contains).ToDictionary(n => n, gpak.Size, StringComparer.Ordinal);
    }

    private static string SoundEntry(string folder, string file) => "audio/" + folder.Trim('/') + "/" + file;
}
