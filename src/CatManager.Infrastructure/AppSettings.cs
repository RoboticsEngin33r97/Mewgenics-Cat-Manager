using System.Text.Json;
using System.Text.Json.Serialization;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.Infrastructure;

public enum AppTheme
{
    Dark,
    Light,
}

/// <summary>A named registry filter saved by the user.</summary>
public sealed record FilterPreset(string Name, CatFilterCriteria Criteria);

/// <summary>Application settings (JSON in the data directory).</summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; } = AppTheme.Dark;

    /// <summary>The save opened last; reopened on start if it still exists.</summary>
    public string? LastSavePath { get; init; }

    /// <summary>Manual path to resources.gpak; null = find it through Steam.</summary>
    public string? GamePackagePath { get; init; }

    /// <summary>Language column of the game's text table ("en", "de", "ru", …).</summary>
    public string GameTextLanguage { get; init; } = "en";

    /// <summary>Show every page in the menu. Off: only Today, My Cats, Family Tree, Photo Studio and Settings.</summary>
    public bool ShowAdvanced { get; init; }

    /// <summary>What the player breeds for; the advice follows it.</summary>
    public GoalKind Goal { get; init; } = GoalKind.Strong;

    /// <summary>Ids of the classes the player wants good cats for; null for a Cleric and a Tank.</summary>
    public IReadOnlyList<string>? WantedClasses { get; init; }

    /// <summary>How many cats the advice keeps; null for four to a room.</summary>
    public int? CatsToKeep { get; init; }

    /// <summary>Show unknown/raw fields in the cat details view.</summary>
    public bool ShowRawFields { get; init; }

    /// <summary>Registry columns the user hid (by column key).</summary>
    public IReadOnlyList<string> HiddenColumns { get; init; } = [];

    public IReadOnlyList<FilterPreset> FilterPresets { get; init; } = [];

    /// <summary>Play the cats' voices (meows, purrs) where a cat is shown animated.</summary>
    public bool CatSounds { get; init; } = true;

    /// <summary>Play the game's sound effects tied to the cat animations (scratching, kneading, licking, …).</summary>
    public bool CatEffectSounds { get; init; } = true;

    /// <summary>Mewgenics humour: the cats' own lines, NPC tips and the app's jokes.</summary>
    public bool Humor { get; init; } = true;

    /// <summary>Show the radio bar at the bottom of the window (the game's radio songs, played from memory).</summary>
    public bool ShowRadio { get; init; } = true;

    public double RadioVolume { get; init; } = 0.4;
    public bool RadioRepeat { get; init; }
    public bool RadioShuffle { get; init; }

    /// <summary>List the songs the game unlocks later in the radio too.</summary>
    public bool RadioIncludeLocked { get; init; }

    /// <summary>Volume of the cats' voices, 0…1.</summary>
    public double CatSoundVolume { get; init; } = 0.6;

    /// <summary>Animate the cats (idle animations, blinking).</summary>
    public bool AnimateCats { get; init; } = true;

    /// <summary>Draw cats in their class's colours instead of their own fur colours.</summary>
    public bool ClassColours { get; init; }

    /// <summary>Draw the items cats wear (head, face, neck, weapon) on them.</summary>
    public bool ShowItems { get; init; }

    /// <summary>Share the open save with paired phones on the home network. Off until the user switches it on.</summary>
    public bool PhoneSync { get; init; }

    /// <summary>Team Builder: ids of the classes the player can choose; null = the basic classes.</summary>
    public IReadOnlyList<string>? TeamClasses { get; init; }

    /// <summary>Team Builder: cats in a team, 1 to 4.</summary>
    public int TeamSize { get; init; } = 4;

    /// <summary>Team Builder: the difficulty the next adventure is played on, 0 for Normal (data/difficulties.gon).</summary>
    public int TeamDifficulty { get; init; }

    /// <summary>Team Builder: leave the cats of the best breeding pairs at home. On from the start; a new name, so that the older setting (off by default) does not switch it off.</summary>
    public bool TeamKeepBestPairs { get; init; } = true;

    /// <summary>Team Builder: weigh each cat's own abilities and passives when suggesting its class, not stats alone.</summary>
    public bool TeamWeighAbilities { get; init; } = true;

    /// <summary>Team Builder, House Boss: weigh abilities and the class mix, not stats alone.</summary>
    public bool HouseWeighAbilities { get; init; } = true;

    /// <summary>Team Builder: the house boss last chosen for a boss-specific team (an id in data/house_boss_info.gon), or null.</summary>
    public string? HouseBoss { get; init; }

    /// <summary>Team Builder, Path Guide: the route last chosen (chapter ids in order), or null for the suggested one.</summary>
    public IReadOnlyList<string>? PathGuideRoute { get; init; }

    /// <summary>Team Builder: the tab last open (Adventure, PathGuide, HouseBoss).</summary>
    public string? TeamBuilderTab { get; init; }
}

/// <summary>Loads and saves <see cref="AppSettings"/>. A broken file is kept aside and defaults are used.</summary>
public sealed class SettingsStore(string? path = null)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path = path ?? AppPaths.SettingsFile;

    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Options) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            File.Copy(_path, _path + ".broken", overwrite: true);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
        File.Move(tmp, _path, overwrite: true);
    }
}
