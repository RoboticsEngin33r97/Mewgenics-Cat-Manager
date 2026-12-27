using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.Infrastructure;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

/// <summary>Difficulty, short fights, quick bosses and electricity in water (BREEDING_FORMULAS.md §27, §29).</summary>
public class AdventureHazardsTests
{
    private static readonly DifficultyInfo Hard = new(1, "Hard", 1.2, 1);

    private static readonly ClassInfo Fighter = new("Fighter", "Fighter", new Dictionary<StatKind, int> { [StatKind.Strength] = 2 }, [], false) { AttackPool = ["Hit"] };
    private static readonly ClassInfo Tinkerer = new("Tinkerer", "Tinkerer", new Dictionary<StatKind, int> { [StatKind.Intelligence] = 2 }, [], true) { AttackPool = ["Hit"], StarterAbilities = ["Charge", "Hat"] };

    private static readonly ChapterInfo[] Map =
    [
        new("alley", "Alley", 1, 1, "a", ["sewers"], [new EncounterInfo("ox", "Ox", EncounterKind.Boss, ["ox"])], "alley"),
        new("sewers", "Sewers", 1, 2, "s", [], [new EncounterInfo("eel", "Eel", EncounterKind.Boss, ["eel"])], "sewers"),
    ];

    private static readonly RouteMap Route = new(Map, new HashSet<string> { "alley", "sewers" });

    private sealed class Catalog : IGameCatalog
    {
        private static readonly AbilityInfo[] Known =
        [
            new("Hit", "Hit", null, null, null, null, AbilityFunction.Damage) { Attack = new AttackDamage(5, DamageScale.None, TakesAction: true) },
            new("Charge", "Charge", null, "Tinkerer", null, null, AbilityFunction.None) { Effects = new HashSet<string> { "CurrentWeaponAddElectricElement" } },
            new("Zap", "Zap", null, null, null, null, AbilityFunction.Damage) { Elements = new HashSet<string> { "Electric" } },
            new("Hat", "Hat", null, "Tinkerer", null, null, AbilityFunction.None),
        ];

        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public IReadOnlyList<ClassInfo> Classes => [Fighter, Tinkerer];
        public IReadOnlyList<ChapterInfo> Chapters => Map;
        public IEnumerable<AbilityInfo> AllAbilities => Known;
        public EnemyInfo? Enemy(string id) => new(id, id, 100, null, false, [], []) { ExtraTurns = id == "eel" ? 2 : 0 };
        public string? ClassName(string classId) => null;
        public AbilityInfo? Ability(string id) => Known.FirstOrDefault(a => a.Id == id);
        public PassiveInfo? Passive(string id) => null;
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
        public FurnitureInfo? Furniture(string id) => null;
        public IReadOnlyList<string>? DisorderPool(string name) => null;
    }

    private static ColonyModel Colony(params string[] abilities)
    {
        var cat = ColonyTests.Cat(1, b =>
        {
            b.Name = "Volt";
            b.Flags = (ulong)CatStatusBits.Owned;
            b.Collar = "Colorless";
            b.Heritable = [6, 6, 6, 6, 6, 6, 6];
            b.Modifiers = [];
            b.Levelling = new int[7];
            b.InjuryStats = new int[7];
            b.Accessible = [.. abilities, .. Enumerable.Repeat("None", 4 - abilities.Length)];
            b.Passives = [("None", 1), ("None", 1)];
            b.Disorders = [("None", 1), ("None", 1)];
            b.Injuries = new int[16];
            b.PartIndices = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
        });
        return ColonyModel.Build(ColonyTests.Snapshot([cat], [new PedigreeEntry(cat.Id, null, null, 0)], [new HouseAssignment(cat.Id, "Floor1_Large", 0, 0, 0)]), new Catalog());
    }

    private static PairReason? ElectricOf(string cls, string[] route, params string[] abilities)
    {
        var colony = Colony(abilities);
        var options = new TeamOptions(new HashSet<string> { cls }, Size: 1);
        var result = PathGuide.Suggest(colony, PathGuide.Profile(Route, route, colony.Catalog), options);
        return PathGuide.Warnings(result, options).SingleOrDefault(w => w.Brief == "Electricity in water");
    }

    [Fact]
    public void A_harder_difficulty_raises_the_health_the_team_must_take_off()
    {
        var colony = Colony();
        var team = new[] { (colony.Cats[new CatId(1)], Fighter) };
        double Damage(DifficultyInfo? d) => new FightPlan(PathGuide.Encounters(Route, ["alley"]), colony.Catalog, difficulty: d).Readiness(team)[0].Answers[0].Coverage;
        Assert.Equal(5 * 5 / 100.0, Damage(null), 9); // 5 damage in each of 5 turns against 100 health
        Assert.Equal(5 * 5 / 120.0, Damage(Hard), 9);
    }

    [Fact]
    public void Only_a_harder_difficulty_warns_and_both_guides_say_it()
    {
        Assert.Null(AdventureHazards.Harder(null));
        Assert.Null(AdventureHazards.Harder(new DifficultyInfo(0, "Normal", 1, 0)));
        Assert.Contains("20 % more health", AdventureHazards.Harder(Hard)!.Text, StringComparison.Ordinal);
        var colony = Colony();
        var options = new TeamOptions(new HashSet<string> { "Fighter" }, Size: 1) { Difficulty = Hard };
        Assert.Contains(PathGuide.Warnings(PathGuide.Suggest(colony, PathGuide.Profile(Route, ["alley"], colony.Catalog), options), options), w => w.Brief == "Harder bosses");
        Assert.Contains(AdventureGuide.Suggest(colony, options, Route).Teams[0].Warnings, w => w.Brief == "Harder bosses");
    }

    [Fact]
    public void A_boss_with_more_turns_weighs_more_and_says_so()
    {
        Assert.Equal(1, FightPlan.TurnWeight(0));
        Assert.Equal(1.3, FightPlan.TurnWeight(2), 9);
        Assert.Equal(FightPlan.TurnWeight(3), FightPlan.TurnWeight(9));
        var colony = Colony();
        var ready = new FightPlan(PathGuide.Encounters(Route, ["alley", "sewers"]), colony.Catalog).Readiness([(colony.Cats[new CatId(1)], Fighter)]);
        Assert.DoesNotContain("turns a round", ready[0].Answers[0].Detail, StringComparison.Ordinal);
        Assert.Contains("3 turns a round", ready[1].Answers[0].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Electricity_warns_only_on_the_way_through_the_sewers()
    {
        Assert.Equal(ReasonKind.Bad, ElectricOf("Fighter", ["alley", "sewers"], "Zap")!.Kind);
        Assert.Equal(ReasonKind.Mixed, ElectricOf("Tinkerer", ["alley", "sewers"])!.Kind); // the collar may bring Charge
        Assert.Equal(ReasonKind.Bad, ElectricOf("Tinkerer", ["alley", "sewers"], "Charge")!.Kind);
        Assert.Null(ElectricOf("Tinkerer", ["alley"], "Charge"));
        Assert.Null(ElectricOf("Fighter", ["alley", "sewers"], "Hat"));
        Assert.Contains(AdventureGuide.Suggest(Colony("Zap"), new TeamOptions(new HashSet<string> { "Fighter" }, Size: 1), Route).Teams[0].Warnings, w => w.Brief == "Electricity in water");
    }

    [Fact]
    public void Normal_is_the_difficulty_until_the_player_chooses() => Assert.Equal(0, new AppSettings().TeamDifficulty);

    [GameInstalledFact]
    public void The_game_s_difficulties_and_boss_turns_are_read()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        Assert.Equal([0, 1, 2, 3], catalog.Difficulties.Select(d => d.Level));
        Assert.Equal([1, 1.2, 1.4, 1.6], catalog.Difficulties.Select(d => d.BossHealth));
        Assert.Equal([0, 1, 2, 3], catalog.Difficulties.Select(d => d.BossEliteTraits));
        Assert.Equal("Hard", catalog.Difficulties[1].Name);
        Assert.Equal(3, catalog.Enemy("Fatso")!.ExtraTurns); // Boris: four turns a round in the game's log
        Assert.Equal(2, catalog.Enemy("Gambit")!.ExtraTurns); // three
        Assert.True(AdventureHazards.IsElectric(catalog.Ability("Electrolyze")));
        Assert.False(AdventureHazards.IsElectric(catalog.Ability("Catbot")));
    }
}
