using System.Buffers.Binary;
using CatManager.Analytics;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class PathGuideTests
{
    // Act 1 as in the game: alley → sewers → caves → meatworld, alley → junkyard → boneyard → meatworld.
    private static ChapterInfo Ch(string id, int chapter, string[] next, params EncounterInfo[] fights) =>
        new(id, id.ToUpperInvariant(), 1, chapter, $"flag_{id}", next, fights, id);

    private static readonly ChapterInfo[] Act1 =
    [
        Ch("alley", 1, ["sewers", "junkyard"], new EncounterInfo("a_boss", "Rat King", EncounterKind.Boss, ["ratking"])),
        Ch("sewers", 2, ["caves"], new EncounterInfo("s_boss", "Ghoul", EncounterKind.Boss, ["ghoul"]), new EncounterInfo("s_mini", "Fire Imp", EncounterKind.Miniboss, ["imp"])),
        Ch("junkyard", 2, ["boneyard"]),
        Ch("caves", 3, ["meatworld"]),
        Ch("boneyard", 3, ["meatworld"]),
        Ch("meatworld", 4, []),
    ];

    private static RouteMap Map(params string[] unlocked) => new(Act1, new HashSet<string>(unlocked));

    private sealed class EnemyCatalog(IReadOnlyList<ChapterInfo> chapters, params EnemyInfo[] enemies) : IGameCatalog
    {
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public IReadOnlyList<ClassInfo> Classes => [];
        public IReadOnlyList<ChapterInfo> Chapters => chapters;
        public EnemyInfo? Enemy(string id) => enemies.FirstOrDefault(e => e.Id == id);
        public string? ClassName(string classId) => null;
        public AbilityInfo? Ability(string id) => null;
        public PassiveInfo? Passive(string id) => null;
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
        public FurnitureInfo? Furniture(string id) => null;
        public IReadOnlyList<string>? DisorderPool(string name) => null;
    }

    private static EnemyInfo Enemy(string id, int health, params (string Key, string? Value)[] passives) =>
        new(id, id, health, null, false, [.. passives.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value))], []);

    [Fact]
    public void A_route_only_runs_through_unlocked_areas()
    {
        var map = Map("alley", "sewers", "junkyard", "caves");
        Assert.Equal(["alley", "sewers", "caves"], map.RouteTo("caves"));
        Assert.Null(map.RouteTo("boneyard"));
        Assert.Null(map.RouteTo("meatworld"));
        Assert.Empty(Map().DefaultRoute());
    }

    [Fact]
    public void Clicking_the_last_area_keeps_the_branch_already_chosen()
    {
        var map = Map("alley", "sewers", "junkyard", "caves", "boneyard", "meatworld");
        Assert.Equal(2, map.RoutesTo("meatworld").Count);
        Assert.Equal(["alley", "junkyard", "boneyard", "meatworld"], map.RouteTo("meatworld", ["alley", "junkyard"]));
        Assert.Equal(["alley", "sewers", "caves", "meatworld"], map.RouteTo("meatworld", ["alley", "sewers"]));
    }

    [Fact]
    public void The_default_route_follows_unlocked_exits_as_far_as_they_go()
    {
        Assert.Equal(["alley", "sewers", "caves"], Map("alley", "sewers", "caves", "boneyard").DefaultRoute());
        Assert.Equal(["alley", "junkyard"], Map("alley", "junkyard").DefaultRoute());
    }

    [Fact]
    public void A_chapter_s_bosses_split_the_chance_and_its_miniboss_pool_too()
    {
        var map = Map("alley", "sewers");
        var fights = PathGuide.Encounters(map, ["alley", "sewers"]);
        Assert.Equal(3, fights.Count);
        Assert.All(fights, f => Assert.Equal(1, f.Chance, 3));
    }

    [Fact]
    public void Enemy_traits_become_counters_threats_and_role_needs()
    {
        var map = Map("alley", "sewers");
        var catalog = new EnemyCatalog(Act1,
            Enemy("ratking", 100, ("Brace", "5")),
            Enemy("ghoul", 80, ("Undead", null)),
            Enemy("imp", 40, ("ElementImmune", "Fire")));
        var profile = PathGuide.Profile(map, ["alley", "sewers"], catalog);

        Assert.Contains(profile.Counters.Counters, c => c is { Kind: CounterKind.Element, Value: "Holy" } && c.Points > 0);
        Assert.Contains(profile.Counters.Counters, c => c is { Kind: CounterKind.Element, Value: "Fire" } && c.Points < 0);
        Assert.True(profile.StatEmphasis.GetValueOrDefault(StatKind.Strength) > 0, "Brace calls for strong hits");
        Assert.Equal(180, profile.BossHealth);
        Assert.Contains(profile.Threats, t => t.Brief.Contains("Undead", StringComparison.Ordinal));
        Assert.All(profile.RoleNeeds.Values, v => Assert.InRange(v, 1, 3));
    }

    [Fact]
    public void A_level_s_boss_spawns_are_found_and_other_spawns_ignored()
    {
        var table = new Dictionary<int, AdventureData.Spawn> { [7] = new("Boris", 10), [8] = new("Rat", 1) };
        var level = new byte[16 + 16];
        BinaryPrimitives.WriteInt32LittleEndian(level.AsSpan(0), 3);
        BinaryPrimitives.WriteInt32LittleEndian(level.AsSpan(4), 20);
        BinaryPrimitives.WriteInt32LittleEndian(level.AsSpan(8), 20);
        BinaryPrimitives.WriteInt32LittleEndian(level.AsSpan(12), 7); // the header's fourth number is no spawn
        Write(level, 16, 5, 6, 7);
        Write(level, 24, 2, 3, 8);
        var found = AdventureData.LevelSpawns(level, table).ToList();
        Assert.Single(found);
        Assert.Equal("Boris", found[0].Character);

        static void Write(byte[] b, int at, ushort x, ushort y, int id)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), x);
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at + 2), y);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at + 4), id);
        }
    }

    [Fact]
    public void A_gated_fight_the_save_has_not_unlocked_cannot_be_met()
    {
        var gate = new EncounterGate("boss_unlock_gambit", "desert", 1);
        ChapterInfo[] chapters =
        [
            new("desert", "DESERT", 2, 1, "flag", [],
            [
                new EncounterInfo("zodiac", "Zodiac", EncounterKind.Boss, ["zodiac"]),
                new EncounterInfo("gambit", "Gambit", EncounterKind.Boss, ["gambit"]) { Gate = gate },
            ], "desert"),
        ];
        var locked = new RouteMap(chapters, new HashSet<string> { "desert" }) { UnlockedFights = new HashSet<string>() };
        var fights = PathGuide.Encounters(locked, ["desert"]);
        Assert.Equal(1, fights.Single(f => f.Encounter.Id == "zodiac").Chance, 3);
        Assert.False(fights.Single(f => f.Encounter.Id == "gambit").Available);
        Assert.Equal(0, fights.Single(f => f.Encounter.Id == "gambit").Chance);
        var catalog = new EnemyCatalog(chapters, Enemy("zodiac", 75), Enemy("gambit", 110, ("Undead", null)));
        Assert.DoesNotContain(PathGuide.Profile(locked, ["desert"], catalog).Threats, t => t.Text.Contains("Gambit", StringComparison.Ordinal));
        Assert.Equal(75, PathGuide.Profile(locked, ["desert"], catalog).BossHealth);

        var open = locked with { UnlockedFights = new HashSet<string> { "gambit" } };
        Assert.All(PathGuide.Encounters(open, ["desert"]), f => Assert.Equal(0.5, f.Chance, 3));

        var unknown = locked with { UnlockedFights = null };
        Assert.All(PathGuide.Encounters(unknown, ["desert"]), f => Assert.True(f.Available));
    }

    [Fact]
    public void Unlock_blocks_that_name_a_boss_become_gates()
    {
        var gon = GonParser.Parse("boss_unlock_queenhippo {\n complete_chapter alley\n repeat 3\n unlock_boss queenhippo\n}\n"
            + "class_unlock_jester {\n complete_chapter dimensionx\n unlock_boss jestercat\n}\nclass_unlock_medic {\n complete_chapter alley\n}\n");
        var gates = AdventureData.Gates(gon);
        Assert.Equal(2, gates.Count);
        Assert.Equal(new EncounterGate("boss_unlock_queenhippo", "alley", 3), gates["queenhippo"]);
        Assert.Equal(new EncounterGate("class_unlock_jester", "dimensionx", 1), gates["jestercat"]);
    }

    [Fact]
    public void A_keyword_puts_the_value_into_its_text()
    {
        Assert.Equal("Takes 4 less damage.", new KeywordInfo("Brace", "Brace", "Takes X less damage.", null).Describe("4"));
        Assert.Equal("Takes 4 less damage.", new KeywordInfo("Brace", "Brace", "Takes {stacks} less damage.", null).Describe("4"));
        Assert.Equal("Moves through units.", new KeywordInfo("Trample", "Trample", null, "Moves through units.").Describe("3"));
    }

    /// <summary>
    /// The pools as the wiki states them (Bosses, 2 Dec 2026: two bosses in each starting chapter, one elsewhere;
    /// Minibosses, 3 Dec 2026: chapter 1 four minibosses plus Arthur, chapter 2 two, chapter 3 one, chapter 4 none;
    /// the area pages, 20 Dec 2026: Queen Hippo after 3 Alley completions, Gambit, Rat King, Bumblefoot and the Infested
    /// Pair after one completion of their area, Arthur with the Jester collar).
    /// </summary>
    [GameInstalledFact]
    public void The_game_s_pools_and_unlocks_match_the_wiki()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        foreach (var c in catalog.Chapters)
        {
            Assert.Equal(c.Chapter == 1 ? 2 : 1, c.Bosses.Count());
            Assert.Equal(c.Chapter switch { 1 => 5, 2 => 2, 3 => 1, _ => 0 }, c.Minibosses.Count());
        }

        var gated = catalog.Chapters.SelectMany(c => c.Encounters.Where(e => e.Gate is not null).Select(e => (c.Id, e.Name, e.Gate!.CompleteChapter, e.Gate.Repeat)))
            .Distinct().OrderBy(x => x.Name).ToList();
        Assert.Equal(
        [
            ("alley", "Arthur", "dimensionx", 1), ("desert", "Arthur", "dimensionx", 1), ("lab", "Arthur", "dimensionx", 1),
            ("bunker", "Bumblefoot", "bunker", 1), ("desert", "Gambit", "desert", 1), ("crater", "Infested Pair", "crater", 1),
            ("alley", "Queen Hippo", "alley", 3), ("sewers", "Rat King", "sewers", 1),
        ], gated.OrderBy(x => x.Name).ThenBy(x => x.Id).ToList());
    }

    [GameInstalledFact]
    public void Every_boss_and_miniboss_has_the_game_s_description_and_a_wiki_note()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        var fights = catalog.Chapters.SelectMany(c => c.Encounters.Select(e => (c.Id, e))).ToList();
        Assert.All(fights, f => Assert.False(string.IsNullOrWhiteSpace(catalog.Enemy(f.e.Enemies[0])?.Description), f.Id + "/" + f.e.Id));
        Assert.All(fights, f => Assert.NotNull(EnemyNotes.For(f.Id, f.e.Id)));

        // No note is left over for a fight the game does not have.
        var keys = fights.Select(f => f.e.Id == "boss" ? f.Id + "/boss" : f.e.Id).ToHashSet();
        Assert.All(EnemyNotes.Keys, k => Assert.Contains(k, keys));

        Assert.Contains("dice", catalog.Enemy("Gambit")!.Description!, StringComparison.Ordinal);
        Assert.NotEmpty(fights.Single(f => f.e.Id == "gambit").e.Quotes);
        Assert.Contains("Hit the die", EnemyNotes.For("desert", "gambit")!.Weak, StringComparison.Ordinal);
        Assert.Equal("Chubs & Nubs", EnemyNotes.For("junkyard", "boss")!.Title);
    }

    [GameInstalledFact]
    public async Task The_real_game_s_map_and_save_give_a_route_and_a_team()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        Assert.True(catalog.Chapters.Count >= 12, $"{catalog.Chapters.Count} chapters");
        Assert.All(catalog.Chapters.Where(c => c.Id != "alley" || c.Act == 1), c => Assert.NotEmpty(c.Bosses));
        Assert.All(catalog.Chapters.SelectMany(c => c.Encounters).SelectMany(e => e.Enemies), id => Assert.NotNull(catalog.Enemy(id)));

        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var map = RouteMap.Read(catalog, snapshot);
        Assert.Contains("alley", map.Unlocked);
        var route = map.DefaultRoute();
        Assert.NotEmpty(route);
        Assert.All(route, id => Assert.True(map.IsUnlocked(id)));
        Assert.NotNull(map.UnlockedFights);
        var profile = PathGuide.Profile(map, route, catalog);
        Assert.NotEmpty(profile.Encounters);
    }
}
