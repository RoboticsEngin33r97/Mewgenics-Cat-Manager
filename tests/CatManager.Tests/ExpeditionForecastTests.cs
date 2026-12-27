using CatManager.Analytics;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

/// <summary>The simulated chance on a route (BREEDING_FORMULAS.md §30).</summary>
public class ExpeditionForecastTests
{
    private static readonly SimPace Sure = new(1, 1, 1, 0);

    private static SimCat Cat(double damage, int con = 6, double heal = 0, bool front = false) => new("Cat", con, [damage, Math.Max(0, damage - 1)], heal, front);

    private static SimEnemy Foe(double health, double damage, int turns = 1, int brace = 0, bool boss = false) => new("Foe", health, damage, turns, brace, false, boss);

    private static SimFight Fight(IEnumerable<SimCat> cats, IEnumerable<SimEnemy> foes, int seed = 1) =>
        ExpeditionSim.Battle([.. cats.Select(c => new ExpeditionSim.Fighter(c))], foes, Sure, new Random(seed));

    [Fact]
    public void A_harmless_enemy_is_beaten_and_one_that_cannot_be_hurt_is_not()
    {
        var easy = Fight([Cat(5)], [Foe(10, 0)]);
        Assert.True(easy.Won);
        Assert.InRange(easy.Rounds, 2, 4); // 5 a turn, half to one and a half of it
        Assert.Empty(easy.Downed);
        Assert.False(Fight([Cat(0)], [Foe(10, 0)]).Won);
    }

    [Fact]
    public void A_team_is_lost_only_when_every_cat_is_down()
    {
        var lost = Fight([Cat(0.1), Cat(0.1)], [Foe(500, 10)]);
        Assert.False(lost.Won);
        Assert.Equal([0, 1], lost.Downed.Order());
    }

    [Fact]
    public void After_a_battle_cats_regain_a_little_and_the_lowest_level_one_rises()
    {
        Assert.Equal([1, 3, 5, 5, 6, 7], new[] { 0, 3, 5, 6, 7, 9 }.Select(ExpeditionSim.Regen)); // wiki: Health
        ExpeditionSim.Fighter[] team = [new(Cat(5)), new(Cat(5))];
        team[0].Health = 10;
        team[1].Health = 0;
        ExpeditionSim.AfterBattle(team, new SimFight(true, 3, [1]), new Random(1));
        Assert.Equal(15, team[0].Health);
        Assert.Equal(1, team[0].Levels);
        Assert.True(team[1].Up);           // back, hurt, and without the level
        Assert.Equal(0, team[1].Levels);
        Assert.True(team[1].Power < 1 || team[1].Constitution < 6);
    }

    private sealed class Catalog(int bossHealth) : IGameCatalog
    {
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public IReadOnlyList<ClassInfo> Classes => [];
        public EnemyInfo? Enemy(string id) => id switch
        {
            "fly" => new("fly", "Fly", 4, null, false, [], ["Bite"]),
            "ox" => new("ox", "Ox", bossHealth, null, false, [], ["Bite"]) { ExtraTurns = 1 },
            _ => null,
        };
        public string? ClassName(string classId) => null;
        public AbilityInfo? Ability(string id) => id == "Bite" ? new("Bite", "Bite", null, null, null, null, AbilityFunction.Damage) { Attack = new AttackDamage(5, DamageScale.None) } : null;
        public PassiveInfo? Passive(string id) => null;
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
        public FurnitureInfo? Furniture(string id) => null;
        public IReadOnlyList<string>? DisorderPool(string name) => null;
    }

    private static ChapterInfo Area(string id, params IReadOnlyList<string>[] battles) =>
        new(id, id, 1, 1, "f", [], [new EncounterInfo("ox", "Ox", EncounterKind.Boss, ["ox"])], id) { Battles = battles };

    private static ExpeditionForecast? Forecast(int bossHealth, SimCat[] team, DifficultyInfo? difficulty = null, params ChapterInfo[] route)
    {
        if (route.Length == 0)
        {
            route = [Area("Meadow", ["fly", "fly"]), Area("Hill", ["fly", "fly", "fly"])];
        }

        return ExpeditionForecast.Of(team, [.. route.SelectMany(c => c.Encounters.Select(e => new RouteEncounter(c, e, 1)))], route, new Catalog(bossHealth), difficulty, runs: 200);
    }

    private static readonly SimCat[] Four = [Cat(5, front: true), Cat(5), Cat(5), Cat(4, heal: 4)];

    [Fact]
    public void Stronger_teams_weaker_bosses_and_shorter_routes_have_the_better_chance()
    {
        var usual = Forecast(120, Four)!;
        Assert.InRange(usual.Success.Middle, 0.02, 0.98);
        Assert.True(Forecast(120, [.. Four.Select(c => c with { Damage = [.. c.Damage.Select(d => 2 * d)] })])!.Success.Middle > usual.Success.Middle);
        Assert.True(Forecast(60, Four)!.Success.Middle > usual.Success.Middle);
        Assert.True(Forecast(120, Four, new DifficultyInfo(3, "Impossible", 1.6, 3))!.Success.Middle < usual.Success.Middle);
        Assert.True(usual.Areas[0].Reached.Middle >= usual.Areas[1].Reached.Middle);
        Assert.True(usual.Success.Low <= usual.Success.High);
        Assert.Equal("Ox", usual.Dangers[0].Name);
        var again = Forecast(120, Four)!;
        Assert.Equal((usual.Success, usual.Areas[0].Here), (again.Success, again.Areas[0].Here)); // the same question, the same answer
    }

    [Fact]
    public void Without_a_team_or_the_levels_there_is_no_forecast()
    {
        Assert.Null(Forecast(100, []));
        Assert.Null(Forecast(100, Four, null, Area("Empty")));
    }

    [Theory]
    [InlineData(0.37, 0.62, "about 30–70 %")]
    [InlineData(0.5, 0.5, "about 40–55 %")]
    [InlineData(0.0, 0.0, "under 15 %")]
    [InlineData(1.0, 1.0, "about 80–95 %")]
    [InlineData(0.0, 1.0, "under 95 %")]
    public void The_chance_is_a_rounded_range_that_never_promises(double low, double high, string text) => Assert.Equal(text, ForecastText.Range(new ChanceRange(low, high)));

    [Fact]
    public void The_words_say_it_is_an_estimate_and_where_to_turn_back()
    {
        Assert.Contains("not a guarantee", ForecastText.Disclaimer, StringComparison.Ordinal);
        ChanceRange good = new(0.8, 0.9), bad = new(0.1, 0.3);
        var forecast = new ExpeditionForecast(bad, [new(Area("Meadow"), good, good), new(Area("Hill"), bad, bad)], [new("Ox", "Hill", 0.6, 0.7)], 100);
        Assert.StartsWith("Estimated chance", ForecastText.Headline(forecast), StringComparison.Ordinal);
        var lines = ForecastText.Lines(forecast);
        Assert.Contains(lines, l => l.Text.StartsWith("Consider going home after Meadow", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Text.Contains("Ox (Hill)", StringComparison.Ordinal));
        Assert.DoesNotContain(ForecastText.Lines(forecast with { Areas = [new(Area("Meadow"), good, good), new(Area("Hill"), good, good)] }), l => l.Brief == "Going home");
    }

    [GameInstalledFact]
    public void The_game_s_common_battles_are_read_and_no_usual_hit_is_a_kill()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        Assert.All(catalog.Chapters, c => Assert.True(c.Battles.Count >= 40, c.Name));
        Assert.Contains(catalog.Chapters.First(c => c.Id == "alley").Battles, b => b.Contains("Fly") && b.Contains("Pooter") && b.Contains("Mangy")); // ch1-70, as in the game's log
        var maker = SimEnemy.Of(catalog.Enemy("AlienBeast"), catalog)!;
        Assert.InRange(maker.Damage, 1, SimEnemy.KillHit);
    }
}
