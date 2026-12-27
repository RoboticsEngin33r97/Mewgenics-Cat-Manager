using CatManager.Core.Models;

namespace CatManager.Core.GameData;

/// <summary>
/// The mutation table a body part slot reads from (data/mutations/&lt;group&gt;.gon). Arms share the legs table.
/// </summary>
public enum MutationGroup
{
    Body,
    Head,
    Tail,
    Legs,
    Eyes,
    Eyebrows,
    Ears,
    Mouth,
    Texture,
}

public static class MutationGroups
{
    public static MutationGroup Of(BodyPartSlot slot) => slot switch
    {
        BodyPartSlot.Body => MutationGroup.Body,
        BodyPartSlot.Head => MutationGroup.Head,
        BodyPartSlot.Tail => MutationGroup.Tail,
        BodyPartSlot.Leg1 or BodyPartSlot.Leg2 or BodyPartSlot.Arm1 or BodyPartSlot.Arm2 => MutationGroup.Legs,
        BodyPartSlot.LeftEye or BodyPartSlot.RightEye => MutationGroup.Eyes,
        BodyPartSlot.LeftEyebrow or BodyPartSlot.RightEyebrow => MutationGroup.Eyebrows,
        BodyPartSlot.LeftEar or BodyPartSlot.RightEar => MutationGroup.Ears,
        BodyPartSlot.Mouth => MutationGroup.Mouth,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };
}

/// <summary>Kind of a mutation-table entry.</summary>
public enum MutationKind
{
    Mutation,
    BirthDefect,
}

/// <summary>A mutation-table entry.</summary>
/// <param name="Label">Name from the comment next to the entry in the game's data file (the game has no name text for mutations).</param>
/// <param name="StatModifiers">Stat changes the entry gives (str, dex, con, int, spd, cha, lck).</param>
/// <param name="Tags">Tags such as common, animal, birth_defect.</param>
public sealed record MutationInfo(
    MutationGroup Group,
    int Index,
    string? Label,
    string? Description,
    MutationKind Kind,
    IReadOnlyDictionary<StatKind, int> StatModifiers,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Passives);

/// <summary>What an ability does in battle, read from its game data (<see cref="AbilityInfo.Functions"/>).</summary>
[Flags]
public enum AbilityFunction
{
    None = 0,
    /// <summary>Deals damage (type_icon attack, melee, ranged or magic, or a non-zero <c>damage</c>).</summary>
    Damage = 1 << 0,
    /// <summary>Damage from a distance (type_icon ranged or magic).</summary>
    RangedDamage = 1 << 1,
    /// <summary>Heals (type_icon heal, or a positive <c>heal</c>).</summary>
    Heal = 1 << 2,
    /// <summary>Protects (type_icon defense).</summary>
    Defense = 1 << 3,
    /// <summary>Strengthens allies (type_icon buff).</summary>
    Buff = 1 << 4,
    /// <summary>Weakens enemies (type_icon debuff).</summary>
    Debuff = 1 << 5,
    /// <summary>Moves (type_icon movement or move).</summary>
    Movement = 1 << 6,
    /// <summary>Summons (type_icon spawn).</summary>
    Spawn = 1 << 7,
}

/// <param name="Icon">Frame label of the AbilityIcon clip (swfs/ability_icons.swf): meta.ability_icon, else the base ability's, else the id.</param>
/// <param name="VariantOf">The ability this one upgrades: an upgraded ("+") ability names its base in <c>variant_of</c>.</param>
/// <param name="Functions">What it does, from <c>meta.type_icon</c>, <c>heal</c> and <c>damage</c> in its block and up its variant_of chain.</param>
public sealed record AbilityInfo(string Id, string Name, string? Description, string? Class, string? VariantOf, string? Icon = null,
    AbilityFunction Functions = AbilityFunction.None)
{
    /// <summary>An upgraded ("+") ability: it is a variant of a base ability.</summary>
    public bool IsUpgraded => VariantOf is not null;

    /// <summary>Its damage elements (<c>elements</c> / <c>element</c> in the game data, e.g. Fire, Water, Electric, Holy), up its variant_of chain.</summary>
    public IReadOnlySet<string> Elements { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The status effects it applies (keys of its <c>effects</c> blocks, e.g. Burn, Poison, Stun, Cleanse, Shield), up its variant_of chain.</summary>
    public IReadOnlySet<string> Effects { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>It knocks targets back (a positive <c>knockback</c> somewhere in it or up its variant_of chain).</summary>
    public bool Knockback { get; init; }

    /// <summary>
    /// It hurts from a distance: an attack whose template (<c>template</c> → data/ability_templates/ability_templates.gon) is a
    /// ranged one, or another damaging ability with a <c>max_range</c> of 3 or more; dashes and jumps are not.
    /// </summary>
    public bool HitsFromAfar { get; init; }

    /// <summary>It does damage and can hit several tiles (<c>target.max_aoe</c> of 1 or more).</summary>
    public bool HitsArea { get; init; }

    /// <summary>It only affects the cat itself (<c>max_range</c> 0 and no area): a status it applies is the cat's own, e.g. the sleep of Cat Nap.</summary>
    public bool SelfOnly { get; init; }

    /// <summary>Its damage and what a use costs; null when it does none or the game data writes it in a way this app does not read.</summary>
    public AttackDamage? Attack { get; init; }
}

/// <summary>The stat an attack's damage grows with (the game data's bonus_melee_damage, bonus_melee_ability_damage, bonus_ranged_damage).</summary>
public enum DamageScale
{
    /// <summary>None: spells and fixed damage.</summary>
    None,
    Melee,
    MeleeAbility,
    Ranged,
}

/// <summary>An attack's damage as the game data states it (<c>damage_instance.damage</c>, <c>target.multihit</c>, <c>cost</c>).</summary>
/// <param name="Base">Damage of one hit before the stat bonus.</param>
/// <param name="Halved">The sum of base and bonus is halved, rounded up (the Monk's basic attack).</param>
/// <param name="TakesAction">It uses the turn's action, as a basic attack does; the others only cost mana.</param>
public sealed record AttackDamage(int Base, DamageScale Scale, double Hits = 1, bool Halved = false, int Mana = 0, bool TakesAction = false,
    bool OncePerTurn = false, bool OncePerFight = false);

/// <summary>What one level of a passive does, as far as the game data says it with plain keys (data/passives).</summary>
/// <param name="Keys">Every effect key in the level's block (HealthRegenUp, Shield, DodgeChance, …).</param>
/// <param name="Inflicts">Statuses it adds to the cat's attacks or gives back to attackers (AddStatusToBasicAttack, CritsApplyStatus, PoisonThorns, …).</param>
/// <param name="ImmuneTo">Statuses and elements it protects from (StatusImmunity, ElementImmune).</param>
public sealed record PassiveTraits(IReadOnlySet<string> Keys, IReadOnlySet<string> Inflicts, IReadOnlySet<string> ImmuneTo)
{
    public static PassiveTraits None { get; } = new(new HashSet<string>(), new HashSet<string>(), new HashSet<string>());
}

/// <param name="IconByLevel">Per-level <c>icon</c> of the passive file (e.g. DejaVu2); levels without one use the id.</param>
public sealed record PassiveInfo(string Id, string Name, string? Class, bool IsDisorder, IReadOnlyDictionary<int, string> DescriptionByLevel, IReadOnlyDictionary<int, string>? IconByLevel = null)
{
    /// <summary>Frame label of the PassiveIcon clip (swfs/ability_icons.swf) for this level.</summary>
    public string IconFor(int level) => IconByLevel?.GetValueOrDefault(level) ?? IconByLevel?.GetValueOrDefault(0) ?? Id;

    /// <summary>What each level does (data/passives).</summary>
    public IReadOnlyDictionary<int, PassiveTraits> TraitsByLevel { get; init; } = new Dictionary<int, PassiveTraits>();

    /// <summary>What the passive does at this level (or the nearest level below it that the data has); <see cref="PassiveTraits.None"/> when the data does not say.</summary>
    public PassiveTraits Traits(int level) =>
        TraitsByLevel.Where(t => t.Key <= Math.Max(1, level)).OrderByDescending(t => t.Key).Select(t => t.Value).FirstOrDefault() ?? PassiveTraits.None;

    public string? Describe(int level) => DescriptionByLevel.TryGetValue(level, out var d) ? d
        : DescriptionByLevel.TryGetValue(0, out var any) ? any : null;
}

/// <param name="Slot">Where it is worn (data/items/*.gon <c>kind</c>: head, face, neck, weapon, trinket).</param>
/// <param name="Frame">Its picture: the 1-based frame of the slot's clips in swfs/catparts.swf (<c>frame</c>); null when not given.</param>
/// <param name="Rarity">The game's rarity id (common, uncommon, rare, very_rare, ...); null when not given.</param>
public sealed record ItemInfo(string Id, string Name, string? Description, string? Slot, int? Frame = null, string? Rarity = null);

/// <summary>
/// Names and descriptions read from the user's own game installation. Every lookup returns null when the
/// game data is unavailable or has no entry, so callers can show the raw id instead of inventing text.
/// </summary>
public interface IGameCatalog
{
    bool IsAvailable { get; }

    /// <summary>Why the catalog is empty, or null if it loaded.</summary>
    string? UnavailableReason { get; }

    string? Language { get; }

    string? ClassName(string classId);
    AbilityInfo? Ability(string id);
    PassiveInfo? Passive(string id);
    ItemInfo? Item(string id);
    MutationInfo? Mutation(MutationGroup group, int index);

    /// <summary>A furniture definition from data/furniture_effects.gon, or null.</summary>
    FurnitureInfo? Furniture(string id) => null;

    /// <summary>A named disorder pool from data/passive_pools.gon in file order (duplicates kept), or null.</summary>
    IReadOnlyList<string>? DisorderPool(string name) => null;

    /// <summary>The collar classes in the game data (data/classes/*.gon), empty without game data.</summary>
    IReadOnlyList<ClassInfo> Classes => [];

    /// <summary>The cats' own lines for a class (data/catquotes.gon: before a boss, setting out, coming home), in the game's language.</summary>
    IReadOnlyList<string> CatQuotes(string classId) => [];

    /// <summary>The reward steps of the NPCs that take cats through the pipe (data/npc_favor_unlocks.gon), empty without game data.</summary>
    IReadOnlyList<NpcFavorTable> FavorTables => [];

    /// <summary>The house NPCs' tips (text keys NPC_&lt;npc&gt;_&lt;npc&gt;_TIPS_&lt;topic&gt;_&lt;n&gt;), each a short dialogue.</summary>
    IReadOnlyList<NpcTip> Tips => [];

    /// <summary>The adventure chapters (data/maps), in the game's chapter order; empty without game data.</summary>
    IReadOnlyList<ChapterInfo> Chapters => [];

    /// <summary>The difficulties the player can choose, the easiest first (data/difficulties.gon); empty without game data.</summary>
    IReadOnlyList<DifficultyInfo> Difficulties => [];

    /// <summary>An enemy character (data/characters), or null.</summary>
    EnemyInfo? Enemy(string id) => null;

    /// <summary>Every ability in the game data.</summary>
    IEnumerable<AbilityInfo> AllAbilities => [];

    /// <summary>A keyword of the game's tooltips (data/keyword_tooltips.gon): passives and statuses such as Brace, Trample, Burn; null when unknown.</summary>
    KeywordInfo? Keyword(string id) => null;
}

/// <summary>Catalog used when no game installation is available.</summary>
public sealed class EmptyGameCatalog(string reason) : IGameCatalog
{
    public bool IsAvailable => false;
    public string? UnavailableReason { get; } = reason;
    public string? Language => null;
    public string? ClassName(string classId) => null;
    public AbilityInfo? Ability(string id) => null;
    public PassiveInfo? Passive(string id) => null;
    public ItemInfo? Item(string id) => null;
    public MutationInfo? Mutation(MutationGroup group, int index) => null;
}

/// <summary>Room and house stats furniture can change (data/furniture_effects.gon).</summary>
public enum RoomStat
{
    Appeal,
    Comfort,
    Stimulation,
    Health,

    /// <summary>Called "Evolution" in the game data and "Mutation" in the game's interface.</summary>
    Evolution,
}

/// <summary>A furniture definition.</summary>
/// <param name="Effects">Room stat changes (power 1 per the game's furniture guide).</param>
/// <param name="OtherEffects">Every other numeric effect, by its key in the game data (e.g. BreedSuppression).</param>
/// <param name="CanBeRare">False when the data says the piece has no rare version; true otherwise (the game's default).</param>
public sealed record FurnitureInfo(
    string Id,
    string Name,
    string? Set,
    bool CanBeRare,
    bool Removed,
    IReadOnlyDictionary<RoomStat, int> Effects,
    IReadOnlyDictionary<string, double> OtherEffects);

/// <summary>
/// One reward step of an NPC that takes cats (data/npc_favor_unlocks.gon). Each cat sent counts one favor toward the
/// step; the step is reached when <paramref name="Favor"/> cats have been sent since the step before.
/// </summary>
/// <param name="Id">The step's id (also stored in the save's npc_progress).</param>
/// <param name="Favor">Cats needed for this step.</param>
/// <param name="Reward">What the step gives, in the game's words (reward_text), or null.</param>
/// <param name="Repeat">How many more times the step repeats after the first, or null for once; see <paramref name="RepeatsForever"/>.</param>
/// <param name="RequiredAge">A cat must be at least this many days old to count (Tracy).</param>
/// <param name="RequiredAct">With <paramref name="RequiredChapter"/>: the act and chapter a cat must have completed to count (Butch).</param>
/// <param name="RequiredDifficulty">The game difficulty the step belongs to, or null for every difficulty.</param>
public sealed record FavorStep(string Id, int Favor, string? Reward, int? Repeat, bool RepeatsForever, int? RequiredAge,
    int? RequiredAct, int? RequiredChapter, int? RequiredDifficulty);

/// <summary>An NPC's reward steps in file order. <paramref name="Npc"/> is the game's block name (Tink, Butch, Frank, Jack, Tracy, OrganGrinder, Beanies, Steven).</summary>
public sealed record NpcFavorTable(string Npc, IReadOnlyList<FavorStep> Steps);

/// <summary>A tip an NPC gives in the house: the lines of one short dialogue, in order.</summary>
public sealed record NpcTip(string Npc, string Topic, IReadOnlyList<string> Lines);

/// <summary>
/// A collar class from the game data.
/// </summary>
/// <param name="Id">Class id as stored on a cat's collar (e.g. "Tank", "Medic", "Colorless").</param>
/// <param name="StatModifiers">The collar's stat changes (<c>stat_mods</c>).</param>
/// <param name="LevelUpStats">The stats the class offers on level-up (<c>levelup_stats</c>), in file order.</param>
/// <param name="Advanced">From advanced_classes.gon.</param>
/// <param name="IdleAnimation">The idle animation the class swaps in (graphics.alt_animations [idle, X]), e.g. "TankIdle"; null when none.</param>
/// <param name="Palettes">The class's rows of textures/palette.png (graphics.palette; the Jester lists several).</param>
/// <param name="Colors">
/// The class colour per palette row, as "#RRGGBB": the row's main colour, which is also the colour of the class's collar.
/// Empty when unknown (Colorless has no palette).
/// </param>
public sealed record ClassInfo(string Id, string Name, IReadOnlyDictionary<StatKind, int> StatModifiers, IReadOnlyList<StatKind> LevelUpStats, bool Advanced, string? IdleAnimation = null, IReadOnlyList<int>? Palettes = null, IReadOnlyList<string>? Colors = null)
{
    /// <summary>The basic attack comes with the collar: the one in <c>attack_pool</c>, or one of several at random (the Jester).</summary>
    public IReadOnlyList<string> AttackPool { get; init; } = [];

    /// <summary>A second attack the class always has (the Tinkerer throws its crafted weapon); empty for the others.</summary>
    public IReadOnlyList<string> ExtraAttacks { get; init; } = [];

    /// <summary>The abilities a cat can get with the collar (<c>starter_abilities</c>); empty when the class has no such list.</summary>
    public IReadOnlyList<string> StarterAbilities { get; init; } = [];

    /// <summary>The abilities the class is offered later (<c>ability_pool</c>).</summary>
    public IReadOnlyList<string> AbilityPool { get; init; } = [];

    /// <summary>The passives of the class (<c>passive_pool</c>); a cat gets one with the collar.</summary>
    public IReadOnlyList<string> PassivePool { get; init; } = [];

    public override string ToString() => Name;
}

/// <summary>
/// A keyword of the game's tooltips (data/keyword_tooltips.gon): the name and text the game shows for a passive or status,
/// e.g. Brace "Takes {stacks} less damage from all sources". Read as the game data states it (aliases followed).
/// </summary>
/// <param name="WithStacks">The text for a value (<c>tooltip_stacks</c>), with {stacks} where the value goes; null when none.</param>
/// <param name="Stackless">The text without a value (<c>tooltip_stackless</c>, else <c>tooltip</c>); null when none.</param>
public sealed record KeywordInfo(string Id, string Name, string? WithStacks, string? Stackless)
{
    /// <summary>The text for a value (or without one when <paramref name="stacks"/> is null or there is no such text).</summary>
    public string? Describe(string? stacks) =>
        stacks is { Length: > 0 } && WithStacks is { } w ? Fill(w, stacks)
        : Stackless ?? WithStacks?.Replace("{stacks}", stacks ?? "", StringComparison.Ordinal);

    /// <summary>Puts the value in: the {stacks} placeholder, or the X the game's text table shows in its place.</summary>
    private static string Fill(string text, string stacks) =>
        text.Contains("{stacks}", StringComparison.Ordinal) ? text.Replace("{stacks}", stacks, StringComparison.Ordinal)
        : System.Text.RegularExpressions.Regex.Replace(text, @"\bX\b", stacks);
}