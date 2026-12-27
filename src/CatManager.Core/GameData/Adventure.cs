namespace CatManager.Core.GameData;

/// <summary>Whether an encounter is a chapter's boss or one of its minibosses.</summary>
public enum EncounterKind
{
    Boss,
    Miniboss,
}

/// <summary>
/// An enemy character from data/characters/*.gon, with what the Path Guide reads from it. Everything here is read as the
/// game data states it; what it means for a fight is the Path Guide's own estimate (BREEDING_FORMULAS.md §26).
/// </summary>
/// <param name="Id">The character id (e.g. QueenHippo); also the stem of its portrait in swfs/portraits.swf (<c>QueenHippoPortrait</c>).</param>
/// <param name="Name">The name in the game's language (graphics.name), else a readable form of the id.</param>
/// <param name="Health">properties.health; null when not given.</param>
/// <param name="Tag">properties.tag (cat, rat, blob, bug, …); null when not given.</param>
/// <param name="Large">properties.size is larger than 1x1 (e.g. 2x2).</param>
/// <param name="Passives">The passives block: key → its value when it is a plain value (Brace 4, StatusImmunity Webbed), else null.</param>
/// <param name="Abilities">Every ability id named in the abilities block (move, attack, spells), in file order.</param>
public sealed record EnemyInfo(string Id, string Name, int? Health, string? Tag, bool Large,
    IReadOnlyList<KeyValuePair<string, string?>> Passives, IReadOnlyList<string> Abilities)
{
    /// <summary>The game's own description of it (its <c>tooltip</c> text, e.g. ENEMY_GAMBIT_DESC); null when it has none.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// Turns it takes each round besides its first: properties dispersed_bonus_turns, evenly_dispersed_bonus_turns,
    /// round_start_bonus_turns and round_end_bonus_turns added up, as it starts the fight (a later phase can differ).
    /// </summary>
    public int ExtraTurns { get; init; }

    /// <summary>The stats block (strength, constitution, …) by stat; a stat that is not given is left out.</summary>
    public IReadOnlyDictionary<Models.StatKind, int> Stats { get; init; } = new Dictionary<Models.StatKind, int>();

    /// <summary>The symbol of its portrait in swfs/portraits.swf.</summary>
    public string Portrait => Id + "Portrait";

    /// <summary>The value of a passive, or null when the enemy does not have it (or it has no plain value).</summary>
    public string? PassiveValue(string key) => Passives.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>True when the enemy has this passive.</summary>
    public bool HasPassive(string key) => Passives.Any(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Name;
}

/// <summary>A difficulty of the game (data/difficulties.gon): Normal, Hard, Crazy, Impossible.</summary>
/// <param name="Level">0 for Normal, 1 for Hard, and so on.</param>
/// <param name="Name">DIFFICULTY_NAME_n in the game's language.</param>
/// <param name="BossHealth">boss_health_multiplier.</param>
/// <param name="BossEliteTraits">boss_elite_buffs: elite traits every boss and miniboss gets.</param>
public sealed record DifficultyInfo(int Level, string Name, double BossHealth, int BossEliteTraits)
{
    public override string ToString() => Name;
}

/// <summary>
/// A boss or miniboss fight of a chapter: the map's <c>bosses</c> / <c>minibosses</c> entry and the enemies its level
/// files place (levels/&lt;folder&gt;/boss|miniboss/&lt;id&gt;/*.lvl, spawn ids of data/spawns.gon categories 8–11).
/// </summary>
/// <param name="Id">The entry's id in the map file (e.g. queenhippo, slime), or "boss" for a chapter whose boss is not listed by name.</param>
/// <param name="Name">The fight's name: the first enemy's name (the game shows the boss's own name).</param>
/// <param name="Enemies">The enemy ids its levels place, main enemy first; empty when no level was found.</param>
public sealed record EncounterInfo(string Id, string Name, EncounterKind Kind, IReadOnlyList<string> Enemies)
{
    /// <summary>What unlocks this fight, when it is not in the pool from the start (data/adventure_progression_unlocks.gon); null when it always is.</summary>
    public EncounterGate? Gate { get; init; }

    /// <summary>What the boss says before the fight (data/boss_cutscene_info.gon <c>quotes</c>, in the game's language); empty when none.</summary>
    public IReadOnlyList<string> Quotes { get; init; } = [];

    public override string ToString() => Name;
}

/// <summary>
/// One chapter (area) of an adventure, from data/maps/&lt;id&gt;.gon and data/chapter_id_enum.gon.
/// </summary>
/// <param name="Id">The chapter id (alley, sewers, …, endoftime).</param>
/// <param name="Name">The area name in the game's language (AREA_NAME_…).</param>
/// <param name="Act">The act (1–3).</param>
/// <param name="Chapter">The chapter within the act (1–4; 4 is the act's secret last chapter).</param>
/// <param name="UnlockFlag">The save flag the game checks to show the area on its map (chapter_id_enum.gon map_areas), e.g. mapflag_CavesUnlocked.</param>
/// <param name="Next">The chapters its exits lead to (exits marked hidden are left out).</param>
/// <param name="Encounters">Its bosses (one of them is met; the map lists alternatives) and minibosses (a pool).</param>
/// <param name="TitleFrame">The frame label of its title art in swfs/map.swf (world_name_frame), e.g. thecore.</param>
public sealed record ChapterInfo(string Id, string Name, int Act, int Chapter, string? UnlockFlag, IReadOnlyList<string> Next,
    IReadOnlyList<EncounterInfo> Encounters, string? TitleFrame)
{
    /// <summary>
    /// The symbol in swfs/map.swf the game draws for an exit into this chapter (the exit's override_art, e.g.
    /// MapNodeExit_Sewers); null for a chapter no exit leads into (the Alley).
    /// </summary>
    public string? Art { get; init; }

    /// <summary>
    /// The enemies of each common battle the chapter can bring (the map's <c>levels.easy</c> folders), one list per level file with
    /// an enemy named once per place it stands; empty when the levels are not there (the phone's copy).
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Battles { get; init; } = [];

    public IEnumerable<EncounterInfo> Bosses => Encounters.Where(e => e.Kind == EncounterKind.Boss);

    public IEnumerable<EncounterInfo> Minibosses => Encounters.Where(e => e.Kind == EncounterKind.Miniboss);

    public override string ToString() => Name;
}

/// <summary>
/// An unlock in data/adventure_progression_unlocks.gon that adds a boss or miniboss to its chapter's pool
/// (<c>unlock_boss &lt;id&gt;</c>), e.g. <c>boss_unlock_gambit { complete_chapter desert; repeat 1; unlock_boss gambit }</c>.
/// Until it fires the fight cannot be met. Whether it has fired is in the save (files/unlocks, list 4).
/// </summary>
/// <param name="UnlockId">The unlock's id (e.g. boss_unlock_queenhippo, class_unlock_jester); the save counts its progress as sfunlockcounter_&lt;id&gt;.</param>
/// <param name="CompleteChapter">The chapter to complete (complete_chapter), or null.</param>
/// <param name="Repeat">How many times (repeat; 1 when not given).</param>
public sealed record EncounterGate(string UnlockId, string? CompleteChapter, int Repeat);
