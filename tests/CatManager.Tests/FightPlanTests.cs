using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

/// <summary>Path Guide's fight-by-fight choice (BREEDING_FORMULAS.md §26a).</summary>
public class FightPlanTests
{
    private static readonly ClassInfo[] AllClasses =
    [
        new("Fighter", "Fighter", new Dictionary<StatKind, int> { [StatKind.Strength] = 2 }, [], false),
        new("Tank", "Tank", new Dictionary<StatKind, int> { [StatKind.Constitution] = 2 }, [], false),
        new("Hunter", "Hunter", new Dictionary<StatKind, int> { [StatKind.Dexterity] = 2 }, [], false),
        new("Medic", "Cleric", new Dictionary<StatKind, int> { [StatKind.Charisma] = 2 }, [], false),
    ];

    private static readonly HashSet<string> Ids = [.. AllClasses.Select(c => c.Id)];

    private static AbilityInfo Ability(string id, string[]? effects = null, string[]? elements = null, AbilityFunction f = AbilityFunction.None, bool self = false, string? cls = null) =>
        new(id, id, null, cls, null, null, f)
        {
            Effects = new HashSet<string>(effects ?? []),
            Elements = new HashSet<string>(elements ?? []),
            SelfOnly = self,
        };

    private sealed class Catalog(ChapterInfo[] chapters, EnemyInfo[] enemies, AbilityInfo[] abilities, PassiveInfo[] passives) : IGameCatalog
    {
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public IReadOnlyList<ClassInfo> Classes => AllClasses;
        public IReadOnlyList<ChapterInfo> Chapters => chapters;
        public IEnumerable<AbilityInfo> AllAbilities => abilities;
        public EnemyInfo? Enemy(string id) => enemies.FirstOrDefault(e => e.Id == id);
        public string? ClassName(string classId) => null;
        public AbilityInfo? Ability(string id) => abilities.FirstOrDefault(a => a.Id == id);
        public PassiveInfo? Passive(string id) => passives.FirstOrDefault(p => p.Id == id);
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
        public FurnitureInfo? Furniture(string id) => null;
        public IReadOnlyList<string>? DisorderPool(string name) => null;
    }

    // One area whose boss poisons and is Undead.
    private static readonly ChapterInfo[] Map =
    [
        new("tomb", "Tomb", 1, 1, "flag", [], [new EncounterInfo("lich", "Lich", EncounterKind.Boss, ["lich"])], "tomb"),
    ];

    private static readonly RouteMap Route = new(Map, new HashSet<string> { "tomb" });

    private static Catalog Game(params AbilityInfo[] extra) => new(Map,
        [new("lich", "Lich", 100, null, false, [new("Undead", null)], ["Venom"])],
        [
            Ability("Venom", ["Poison"], f: AbilityFunction.Damage),
            Ability("Wash", ["Cleanse"]),
            Ability("Smite", elements: ["Holy"], f: AbilityFunction.Damage),
            Ability("Lick", f: AbilityFunction.Heal, self: true),
            Ability("Mend", f: AbilityFunction.Heal),
            Ability("Nap", ["Sleep", "Cleanse"], self: true),
            .. extra,
        ],
        []);

    private static CatRecord Cat(long id, int[] stats, params string[] abilities) =>
        ColonyTests.Cat(id, b =>
        {
            b.Name = $"Cat{id}";
            b.Flags = (ulong)CatStatusBits.Owned;
            b.Collar = "Colorless";
            b.Heritable = stats;
            b.Modifiers = [];
            b.Levelling = new int[7];
            b.InjuryStats = new int[7];
            b.Accessible = [.. abilities, .. Enumerable.Repeat("None", 4 - abilities.Length)];
            b.Passives = [("None", 1), ("None", 1)];
            b.Disorders = [("None", 1), ("None", 1)];
            b.Injuries = new int[16];
            b.PartIndices = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
        });

    private static ColonyModel Colony(IGameCatalog catalog, params CatRecord[] cats) =>
        ColonyModel.Build(ColonyTests.Snapshot(cats, [.. cats.Select(r => new PedigreeEntry(r.Id, null, null, 0))],
            cats.Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0))), catalog);

    [Fact]
    public void A_boss_s_abilities_and_traits_say_what_helps()
    {
        var needs = FightPlan.NeedsOf(PathGuide.Encounters(Route, ["tomb"])[0], Game());
        Assert.Contains(needs, n => n.Tools.Contains("Holy"));
        Assert.Contains(needs, n => n.Tools.Contains("Cleanse") && n.Label.Contains("Poison", StringComparison.Ordinal));
        Assert.Contains(needs, n => n.Tools.Contains("Heal"));
    }

    [Fact]
    public void The_cats_with_the_answers_go_before_cats_with_slightly_better_stats()
    {
        var catalog = Game();
        var colony = Colony(catalog,
            Cat(1, [6, 6, 6, 6, 6, 6, 6]), Cat(2, [6, 6, 6, 6, 6, 6, 6]), Cat(3, [6, 6, 6, 6, 6, 6, 6]), Cat(4, [6, 6, 6, 6, 6, 6, 6]),
            Cat(5, [5, 5, 6, 5, 5, 5, 5], "Wash"), Cat(6, [5, 5, 6, 5, 5, 5, 5], "Smite"));
        var options = new TeamOptions(Ids);
        Assert.Equal([1, 2, 3, 4], TeamPlanner.Suggest(colony, options).Teams[0].Members.Select(m => m.Cat.Id.Value).Order());

        var result = PathGuide.Suggest(colony, PathGuide.Profile(Route, ["tomb"], catalog), options);
        var team = result.Team!.Members.Select(m => m.Cat.Id.Value).ToList();
        Assert.Contains(5, team);
        Assert.Contains(6, team);
        var fight = Assert.Single(result.Readiness);
        Assert.Contains(fight.Answers, a => a.Sure && a.By == "Cat5: Wash");
        Assert.Contains(result.Team.Members.Single(m => m.Cat.Id.Value == 6).Notes, n => n.Text.Contains("Smite helps against Lich", StringComparison.Ordinal));
    }

    [Fact]
    public void Damage_adds_up_over_the_team_and_is_measured_against_health_and_brace()
    {
        AbilityInfo[] abilities = [Ability("Hit", f: AbilityFunction.Damage) with { Attack = new(8, DamageScale.None, TakesAction: true) }];
        FightReadiness Ready(int cats, params KeyValuePair<string, string?>[] passives)
        {
            var catalog = new Catalog(Map, [new("lich", "Lich", 400, null, false, passives, [])], abilities, []);
            var colony = Colony(catalog, [.. Enumerable.Range(1, cats).Select(i => Cat(i, [5, 5, 5, 5, 5, 5, 5], "Hit"))]);
            var plan = new FightPlan(PathGuide.Encounters(Route, ["tomb"]), catalog);
            return plan.Readiness([.. colony.Cats.Values.Select(c => (c, AllClasses[0]))])[0];
        }

        NeedAnswer Damage(FightReadiness r) => Assert.Single(r.Answers, a => a.Detail is not null);
        Assert.Equal(0.1, Damage(Ready(1)).Coverage, 9); // 8 a turn, 40 of 400 in five turns
        Assert.Equal(0.4, Damage(Ready(4)).Coverage, 9);
        var brace = Damage(Ready(4, new KeyValuePair<string, string?>("Brace", "10")));
        Assert.Equal(0.05, brace.Coverage, 9);           // every hit does 1
        Assert.Contains("Brace 10", brace.Need.Label, StringComparison.Ordinal);
        Assert.Equal(ReasonKind.Bad, brace.Describe(brace.Need.Label).Kind);
        Assert.True(Ready(4).Share > Ready(1).Share);
    }

    [Fact]
    public void A_second_cat_with_the_same_answer_adds_nothing_and_a_heal_for_itself_is_no_healer()
    {
        var catalog = Game();
        var colony = Colony(catalog, Cat(1, [5, 5, 5, 5, 5, 5, 5], "Wash"), Cat(2, [5, 5, 5, 5, 5, 5, 5], "Wash"),
            Cat(3, [5, 5, 5, 5, 5, 5, 5], "Lick"), Cat(4, [5, 5, 5, 5, 5, 5, 5], "Mend"), Cat(5, [5, 5, 5, 5, 5, 5, 5], "Nap"));
        var plan = new FightPlan(PathGuide.Encounters(Route, ["tomb"]), catalog);
        double Points(params long[] ids) => plan.Points([.. ids.Select((id, i) => (colony.Cats[new CatId(id)], AllClasses[i]))]);
        Assert.True(Points(1) > 0);
        Assert.Equal(Points(1), Points(1, 2), 9);
        Assert.Equal(0, Points(3), 9);
        Assert.Equal(0, Points(5), 9);
        Assert.True(Points(1, 4) > Points(1, 2));
    }

    [Fact]
    public void A_class_may_be_offered_an_answer_but_that_counts_less_than_having_it()
    {
        // Two of the Cleric's four own abilities cleanse: 1 − (1 − 0.5)² = 0.75.
        var catalog = Game(Ability("C1", ["Cleanse"], cls: "Medic"), Ability("C2", ["Cleanse"], cls: "Medic"), Ability("C3", cls: "Medic"), Ability("C4", cls: "Medic"));
        var plan = new FightPlan(PathGuide.Encounters(Route, ["tomb"]), catalog);
        var need = new FightNeed("Cleanse", ["Cleanse"], 1, false);
        Assert.Equal(0.75, plan.ClassChance(AllClasses[3], need), 9);
        Assert.Equal(0, plan.ClassChance(AllClasses[0], need), 9);
    }

    [Fact]
    public void The_search_finds_the_best_team_of_all()
    {
        // Every team of 3 of 6 cats in 4 classes, by hand, against the search.
        var catalog = Game(Ability("C1", ["Cleanse"], cls: "Medic"), Ability("C2", cls: "Medic"), Ability("H1", elements: ["Holy"], cls: "Hunter"));
        var random = new Random(4);
        string[] own = ["Wash", "Smite", "Mend", "Lick", "Nap", "Wash"];
        for (var round = 0; round < 10; round++)
        {
            var colony = Colony(catalog, [.. Enumerable.Range(1, 6).Select(i => Cat(i, [.. Enumerable.Range(0, 7).Select(_ => random.Next(3, 8))], own[i - 1]))]);
            var profile = PathGuide.Profile(Route, ["tomb"], catalog);
            var plan = new FightPlan(profile.Encounters, catalog);
            var options = new TeamOptions(Ids, Size: 3);
            var found = PathGuide.Suggest(colony, profile, options).Team!;

            var cats = colony.Cats.Values.OrderBy(c => c.Id).ToList();
            double Own(CatOverview c, ClassInfo k) => ClassAdvisor.RankCats([c], ClassProfile.FromGameData(k))[0].Score
                + TeamPlanner.AbilityFit(c, k, catalog, TeamAbilityWeights.Default).Bonus + PathGuide.Fit(c, k, profile, catalog).Points;
            var best = double.MinValue;
            Walk([], 0);
            Assert.Equal(best, found.Score + found.Bonus, 6);

            void Walk(List<(CatOverview, ClassInfo)> team, int from)
            {
                if (team.Count == 3)
                {
                    best = Math.Max(best, team.Sum(t => Own(t.Item1, t.Item2)) + plan.Points(team));
                    return;
                }

                for (var i = from; i < cats.Count; i++)
                {
                    foreach (var k in AllClasses.Where(k => team.All(t => t.Item2 != k)))
                    {
                        Walk([.. team, (cats[i], k)], i + 1);
                    }
                }
            }
        }
    }

    [Fact]
    public void Frail_cats_lose_points_and_a_short_team_is_warned_about()
    {
        var catalog = Game();
        var colony = Colony(catalog, Cat(1, [5, 5, 3, 5, 5, 5, 5]), Cat(2, [5, 5, 8, 5, 5, 5, 5]));
        var profile = PathGuide.Profile(Route, ["tomb"], catalog);
        var fighter = AllClasses[0];
        Assert.Equal(-0.7 * 3, PathGuide.Fit(colony.Cats[new CatId(1)], fighter, profile, catalog).Points, 9);
        Assert.Equal(0.4, PathGuide.Fit(colony.Cats[new CatId(2)], fighter, profile, catalog).Points, 9);

        var options = new TeamOptions(Ids);
        var warnings = PathGuide.Warnings(PathGuide.Suggest(colony, profile, options), options);
        Assert.Contains(warnings, w => w.Brief == "Short team");
        Assert.Contains(warnings, w => w.Brief == "Weak point" && w.Text.Contains("Lich", StringComparison.Ordinal));
    }

    [Fact]
    public void The_adventure_team_counts_answers_and_health_unless_abilities_are_off()
    {
        var catalog = Game();
        var colony = Colony(catalog,
            Cat(1, [6, 6, 6, 6, 6, 6, 6]), Cat(2, [6, 6, 6, 6, 6, 6, 6]), Cat(3, [6, 6, 6, 6, 6, 6, 6]), Cat(4, [6, 6, 6, 6, 6, 6, 6]),
            Cat(5, [5, 5, 6, 5, 5, 5, 5], "Wash"), Cat(6, [5, 5, 6, 5, 5, 5, 5], "Mend"));
        var options = new TeamOptions(Ids);
        var result = AdventureGuide.Suggest(colony, options, Route);
        var team = result.Teams[0];
        Assert.Contains(5, team.Team.Members.Select(m => m.Cat.Id.Value));
        Assert.Contains(6, team.Team.Members.Select(m => m.Cat.Id.Value));
        Assert.Equal((1, 1), (result.Fights, result.Areas));
        Assert.Contains(team.Answers, a => a.Kind == ReasonKind.Good && a.Text == "Cleanse (helps in 1 of 1 fights). Cat5: Wash.");
        Assert.Equal("Weak cats", Assert.Single(team.Warnings).Brief); // 39 on average; all of one sex, so no pair to breed
        Assert.All(team.Team.Members, m => Assert.DoesNotContain("route", m.Explain(), StringComparison.Ordinal));

        var stats = AdventureGuide.Suggest(colony, options with { Abilities = TeamAbilityWeights.Default with { WeighAbilities = false } }, Route);
        Assert.Equal([1, 2, 3, 4], stats.Teams[0].Team.Members.Select(m => m.Cat.Id.Value).Order());
        Assert.Empty(stats.Teams[0].Answers);
        Assert.Equal(0, stats.Teams[0].Team.Bonus);
    }

    [Fact]
    public void The_adventure_team_warns_and_works_without_unlocked_areas()
    {
        var colony = Colony(Game(), Cat(1, [5, 5, 3, 5, 5, 5, 5]));
        var result = AdventureGuide.Suggest(colony, new TeamOptions(Ids), RouteMap.Empty);
        Assert.Equal(0, result.Fights);
        Assert.Equal(0, result.Teams[0].Team.Bonus);
        Assert.Empty(result.Teams[0].Answers);
        Assert.Contains(result.Teams[0].Warnings, w => w.Brief == "Short team");
        // The class that adds CON is the safest for it; in any other it is frail.
        Assert.Contains("health", result.Teams[0].Team.Members[0].Explain(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_role_comes_from_reach_and_not_from_a_heal_for_itself()
    {
        Assert.Equal(TeamRole.Ranged, HouseDefence.AbilityRole(Ability("Shot", f: AbilityFunction.Damage) with { HitsFromAfar = true }));
        Assert.Equal(TeamRole.None, HouseDefence.AbilityRole(Ability("Lick", f: AbilityFunction.Heal, self: true)));
        Assert.Equal(TeamRole.Healer, HouseDefence.AbilityRole(Ability("Mend", f: AbilityFunction.Heal)));
    }

    [Fact]
    public void A_class_brings_its_basic_attack_and_the_chances_of_its_starter_passive_and_level_up()
    {
        // Starter list: 1 of 2 cleanses. Pool: 1 of 4. Passives: 1 of 2. 1 − 0.5 × 0.75 × 0.5 = 0.8125.
        var catalog = new Catalog(Map, [new("lich", "Lich", 100, null, false, [new("Undead", null)], ["Venom"])],
            [
                Ability("Venom", ["Poison"], f: AbilityFunction.Damage), Ability("C1", ["Cleanse"]), Ability("C2"), Ability("C3"), Ability("C4"),
                Ability("Song", f: AbilityFunction.Heal),
                Ability("Touch", ["ContextualHeal"], ["Holy"], AbilityFunction.Damage),
                Ability("Spit", f: AbilityFunction.Damage) with { HitsFromAfar = true },
            ],
            [
                new PassiveInfo("Pure", "Pure", "Medic", false, new Dictionary<int, string>()) { TraitsByLevel = new Dictionary<int, PassiveTraits> { [1] = new(new HashSet<string>(), new HashSet<string> { "Cleanse" }, new HashSet<string>()) } },
                new PassiveInfo("Dull", "Dull", "Medic", false, new Dictionary<int, string>()),
            ]);
        var cleric = AllClasses[3] with { AttackPool = ["Touch"], StarterAbilities = ["C1", "C2"], AbilityPool = ["C1", "C2", "C3", "C4"], PassivePool = ["Pure", "Dull"] };
        var plan = new FightPlan(PathGuide.Encounters(Route, ["tomb"]), catalog);
        Assert.Equal(0.8125, plan.ClassChance(cleric, new FightNeed("Cleanse", ["Cleanse"], 1, false)), 9);

        var cat = Colony(catalog, Cat(1, [5, 5, 5, 5, 5, 5, 5])).Cats[new CatId(1)];
        List<string> Sure(ClassInfo cls) => [.. plan.Readiness([(cat, cls)])[0].Answers.Where(a => a.Sure).Select(a => a.Need.Tools[0]).Order()];
        Assert.Equal(["Heal", "Holy"], Sure(cleric));
        Assert.Empty(Sure(AllClasses[2] with { AttackPool = ["Song"] })); // a weak heal is no healer
        Assert.Contains(plan.General([(cat, AllClasses[3] with { AttackPool = ["Touch"], ExtraAttacks = ["Spit"] })]), a => a.Brief == "Healing" && a.Kind == ReasonKind.Good);
    }

    [Theory]
    [InlineData("template melee_attack", false)] // one tile in front
    [InlineData("template melee_attack\n target {\n max_aoe 2\n }", true)]
    [InlineData("template melee_attack\n target {\n aoe_mode custom\n custom_aoe [[1, 0], [0, 1]]\n }", true)]
    [InlineData("template melee_attack\n target {\n target_mode none\n aoe_mode cross\n }", true)]
    [InlineData("template straightshot_attack", false)] // the area is how far it flies
    public void A_plain_melee_hit_is_no_area_damage(string body, bool area)
    {
        var catalog = GameCatalog.FromParts(GameTextTable.Parse("KEY,en\n"),
        [
            ("data/ability_templates/ability_templates.gon", GonParser.Parse("template_melee_attack {\n target {\n aoe_mode line\n max_aoe 1\n }\n}\ntemplate_straightshot_attack {\n target {\n max_aoe 10\n }\n}\n")),
            ("data/abilities/a.gon", GonParser.Parse("Hit {\n " + body + "\n}\n")),
        ]);
        Assert.Equal(area, catalog.Ability("Hit")!.HitsArea);
    }

    [GameInstalledFact]
    public async Task Every_cat_with_a_class_got_a_starter_ability_and_a_class_passive()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        foreach (var c in catalog.Classes.Where(c => !ClassAdvisor.IsCollarless(c.Id)))
        {
            Assert.NotEmpty(c.AttackPool);
            Assert.All(c.AttackPool.Concat(c.ExtraAttacks).Concat(c.StarterAbilities).Concat(c.AbilityPool), a => Assert.NotNull(catalog.Ability(a)));
            Assert.All(c.PassivePool, p => Assert.NotNull(catalog.Passive(p)));
        }

        if (GameInstall.Save("steamcampaign01.sav") is not { } save)
        {
            return;
        }

        var colony = ColonyModel.Build(await new CatManager.SaveParser.SaveFileReader().ReadAsync(save), catalog);
        foreach (var cat in colony.Cats.Values)
        {
            if (catalog.Classes.FirstOrDefault(c => c.Id == cat.Record.Collar) is { StarterAbilities.Count: > 0 } cls && cat.Record.Level > 0)
            {
                Assert.Contains(cat.ActiveAbilities, a => cls.StarterAbilities.Contains(catalog.Ability(a)?.VariantOf ?? a));
                Assert.Contains(cat.Passives, p => cls.PassivePool.Contains(p.Id));
            }
        }
    }

    [Fact]
    public void Reach_comes_from_the_template_and_a_passive_s_effects_from_its_level()
    {
        var catalog = GameCatalog.FromParts(GameTextTable.Parse("KEY,en\n"),
        [
            ("data/ability_templates/ability_templates.gon", GonParser.Parse(
                "template_ranged_attack {\n target {\n max_range 4\n max_aoe 0\n }\n}\ntemplate_self_buff {\n target {\n max_range 0\n max_aoe 0\n }\n}\n")),
            ("data/abilities/a.gon", GonParser.Parse(
                "Shot {\n template ranged_attack\n}\nShot2 {\n variant_of Shot\n target {\n max_aoe 1\n }\n}\nNap {\n template self_buff\n damage_instance {\n effects {\n Sleep 1\n }\n }\n}\n")),
            ("data/passives/p.gon", GonParser.Parse(
                "Paws {\n 1 {\n passives {\n AddStatusToBasicAttack {\n Slow 1\n }\n }\n }\n 2 {\n passives {\n StatusImmunity [Burn]\n HealthRegenUp 1\n }\n }\n}\n")),
        ]);
        Assert.True(catalog.Ability("Shot")!.HitsFromAfar);
        Assert.False(catalog.Ability("Shot")!.HitsArea);
        Assert.True(catalog.Ability("Shot2")!.HitsArea);
        Assert.True(catalog.Ability("Nap")!.SelfOnly);
        Assert.DoesNotContain("Sleep", FightPlan.ToolsOf(catalog.Ability("Nap")!));
        var paws = catalog.Passive("Paws")!;
        Assert.Contains("Slow", paws.Traits(1).Inflicts);
        Assert.Contains("Burn", paws.Traits(2).ImmuneTo);
        Assert.True(FightPlan.IsTough(paws, 2));
        Assert.False(FightPlan.IsTough(paws, 1));
    }

    [GameInstalledFact]
    public void Every_wiki_answer_belongs_to_a_real_fight_and_to_something_a_cat_can_have()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        var fights = catalog.Chapters.SelectMany(c => c.Encounters.Select(e => e.Id == "boss" ? c.Id + "/boss" : e.Id)).ToHashSet();
        Assert.All(WikiNeeds.Keys, k => Assert.Contains(k, fights));

        var tools = catalog.AllAbilities.SelectMany(FightPlan.ToolsOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var passives = catalog.Chapters.SelectMany(c => c.Encounters.SelectMany(e => WikiNeeds.For(c.Id, e.Id))).SelectMany(n => n.Tools).Distinct()
            .Where(t => !tools.Contains(t) && catalog.Passive(t) is null).ToList();
        Assert.Empty(passives);

        // The Hunter shoots: most of its abilities reach from afar. Cat Nap's sleep is its own.
        var hunter = catalog.AllAbilities.Where(a => a.Class == "Hunter" && a.VariantOf is null).ToList();
        Assert.True(hunter.Count(a => a.HitsFromAfar) > hunter.Count / 2);
        Assert.True(catalog.Ability("CatNap")!.SelfOnly);
        Assert.Contains("Heal", FightPlan.ToolsOf(catalog.Passive("HealingAura")!, 1));
    }
}
