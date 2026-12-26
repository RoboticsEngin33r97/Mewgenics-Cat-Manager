using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.SaveParser;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class TeamPlannerTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;

    private static readonly ClassInfo Fighter = new("Fighter", "Fighter", new Dictionary<StatKind, int> { [StatKind.Strength] = 2 }, [], false);
    private static readonly ClassInfo Mage = new("Mage", "Mage", new Dictionary<StatKind, int> { [StatKind.Intelligence] = 2 }, [], false);
    private static readonly ClassInfo Tank = new("Tank", "Tank", new Dictionary<StatKind, int> { [StatKind.Constitution] = 2 }, [], false);
    private static readonly ClassInfo Monk = new("Monk", "Monk", new Dictionary<StatKind, int> { [StatKind.Speed] = 2 }, [], true);
    private static readonly ClassInfo Medic = new("Medic", "Cleric", new Dictionary<StatKind, int>(), [], false);
    private static readonly ClassInfo Hunter = new("Hunter", "Hunter", new Dictionary<StatKind, int>(), [], false);
    private static readonly ClassInfo None = new("Colorless", "Collarless", new Dictionary<StatKind, int>(), [], false);

    private sealed class ClassCatalog(ClassInfo[] classes, IReadOnlyDictionary<string, AbilityInfo>? abilities = null, IReadOnlyDictionary<string, PassiveInfo>? passives = null) : IGameCatalog
    {
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public string? Language => "en";
        public IReadOnlyList<ClassInfo> Classes => classes;
        public string? ClassName(string classId) => null;
        public AbilityInfo? Ability(string id) => abilities?.GetValueOrDefault(id);
        public PassiveInfo? Passive(string id) => passives?.GetValueOrDefault(id);
        public ItemInfo? Item(string id) => null;
        public MutationInfo? Mutation(MutationGroup group, int index) => null;
        public FurnitureInfo? Furniture(string id) => null;
        public IReadOnlyList<string>? DisorderPool(string name) => null;
    }

    // Stats: STR, DEX, CON, INT, SPD, CHA, LCK.
    private static CatRecord Cat(long id, int[] stats, string collar = "Colorless", ulong extra = 0, int[]? levelling = null, int level = 1, int[]? injuryStats = null,
        string[]? abilities = null, (string, int)[]? passives = null, (string, int)[]? disorders = null) =>
        ColonyTests.Cat(id, b =>
        {
            b.Name = $"Cat{id}";
            b.Flags = Owned | extra;
            b.Collar = collar;
            b.Heritable = stats;
            b.Modifiers = [];
            b.Levelling = levelling ?? new int[7];
            b.Level = level;
            b.InjuryStats = injuryStats ?? new int[7];
            if (abilities is not null)
            {
                b.Accessible = [.. abilities, .. Enumerable.Repeat("None", Math.Max(0, 4 - abilities.Length))];
                b.Passives = [.. passives ?? [], .. Enumerable.Repeat(("None", 1), Math.Max(0, 2 - (passives?.Length ?? 0)))];
                b.Disorders = [.. disorders ?? [], .. Enumerable.Repeat(("None", 1), Math.Max(0, 2 - (disorders?.Length ?? 0)))];
            }

            b.Injuries = new int[16];
            b.PartIndices = [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
        });

    private static ColonyModel Colony(params CatRecord[] records) => Colony(null, records);

    private static ColonyModel Colony(IReadOnlyDictionary<string, AbilityInfo>? abilities, params CatRecord[] records) => Colony(abilities, null, records);

    private static ColonyModel Colony(IReadOnlyDictionary<string, AbilityInfo>? abilities, IReadOnlyDictionary<string, PassiveInfo>? passives, params CatRecord[] records)
    {
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        return ColonyModel.Build(ColonyTests.Snapshot(records, pedigree, house), new ClassCatalog([Fighter, Mage, Tank, Monk, None, Medic, Hunter], abilities, passives));
    }

    private static HashSet<string> Basic => ["Fighter", "Mage", "Tank"];

    [Fact]
    public void The_best_team_is_the_best_sum_not_each_cats_best_class()
    {
        // Cat 1 is the best Fighter and the best Mage; cat 2 is a good Fighter only, cat 3 a good Mage only.
        // Giving cat 1 its best class first (Fighter 7) leaves Mage 3: 10. The best team is cat 2 Fighter 6 + cat 1 Mage 7 = 13.
        var colony = Colony(
            Cat(1, [7, 3, 3, 7, 3, 3, 3]),
            Cat(2, [6, 3, 3, 3, 3, 3, 3]),
            Cat(3, [3, 3, 3, 3, 3, 3, 3]));

        var result = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter", "Mage" }, Size: 2));

        var best = result.Teams[0];
        Assert.Equal(13, best.Score, 9);
        Assert.Equal([("Fighter", 2L), ("Mage", 1L)], best.Members.Select(m => (m.Class.Id, m.Cat.Id.Value)));
        var fighter = best.Members[0];
        Assert.Equal(2, fighter.Rank);
        Assert.Equal(["Cat1"], fighter.Better);
        Assert.Contains(fighter.Notes, n => n.Kind == ReasonKind.Mixed);
    }

    [Fact]
    public void Each_class_once_only_collarless_cats_at_home_and_only_ticked_classes()
    {
        var colony = Colony(
            Cat(1, [7, 3, 3, 3, 3, 3, 3]),
            Cat(2, [7, 3, 3, 3, 3, 3, 3]),
            Cat(3, [3, 3, 7, 3, 3, 3, 3]),
            Cat(4, [3, 3, 3, 3, 9, 3, 3]),                                     // a great Monk, but Monk is not ticked
            Cat(5, [9, 9, 9, 9, 9, 9, 9], collar: "Fighter"),                  // already has a class
            Cat(6, [9, 9, 9, 9, 9, 9, 9], extra: (ulong)CatStatusBits.Retired)); // retired

        var result = TeamPlanner.Suggest(colony, new TeamOptions(Basic));

        Assert.Equal([1L, 2L, 3L, 4L], result.Candidates.Select(c => c.Id.Value));
        var best = result.Teams[0];
        Assert.Equal(3, best.Members.Count); // three classes ticked: no class twice
        Assert.Equal(best.Members.Count, best.Members.Select(m => m.Class.Id).Distinct().Count());
        Assert.DoesNotContain(best.Members, m => m.Class.Id == "Monk");
        Assert.Equal(3, result.Teams.Count); // the best and two alternatives
        Assert.True(result.Teams[0].Score >= result.Teams[1].Score && result.Teams[1].Score >= result.Teams[2].Score);

        var withMonk = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string>(Basic) { "Monk" }));
        Assert.Contains(withMonk.Teams[0].Members, m => m.Class.Id == "Monk" && m.Cat.Id.Value == 4);
        Assert.Equal(4, withMonk.Teams[0].Members.Count);
    }

    [Fact]
    public void Kittens_cannot_go_on_an_adventure()
    {
        // The test save is on day 30: born day 30 is 0 days old, day 29 is 1 day old (both kittens), day 28 is 2 days old.
        var newborn = ColonyTests.Cat(1, b => { b.Flags = Owned; b.Collar = "Colorless"; b.Heritable = [9, 9, 9, 9, 9, 9, 9]; b.Birthday = 30; });
        var oneDay = ColonyTests.Cat(2, b => { b.Flags = Owned; b.Collar = "Colorless"; b.Heritable = [9, 9, 9, 9, 9, 9, 9]; b.Birthday = 29; });
        var twoDays = ColonyTests.Cat(3, b => { b.Flags = Owned; b.Collar = "Colorless"; b.Heritable = [5, 3, 3, 3, 3, 3, 3]; b.Birthday = 28; });
        var colony = Colony(newborn, oneDay, twoDays);

        var result = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter" }));

        Assert.True(TeamPlanner.IsKitten(colony.Cats[new CatId(2)]));
        Assert.False(TeamPlanner.IsKitten(colony.Cats[new CatId(3)]));
        Assert.Equal([3L], result.Candidates.Select(c => c.Id.Value));
        Assert.Equal(2, result.Kittens);
        Assert.Equal(3, result.Teams[0].Members.Single().Cat.Id.Value);
    }

    [Fact]
    public void Breeders_can_be_left_home_and_otherwise_get_a_note()
    {
        var colony = Colony(
            Cat(1, [7, 3, 3, 3, 3, 3, 3]),
            Cat(2, [5, 3, 3, 3, 3, 3, 3]));
        var breeders = new HashSet<CatId> { new(1) };

        var sent = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter" }, Breeders: breeders));
        var kept = TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter" }, LeaveHome: breeders, Breeders: breeders));

        Assert.Equal(1, sent.Teams[0].Members.Single().Cat.Id.Value);
        Assert.Contains(sent.Teams[0].Members[0].Notes, n => n.Brief == "Good breeder");
        Assert.Equal((2L, 1), (kept.Teams[0].Members.Single().Cat.Id.Value, kept.LeftHome));
        Assert.Equal(["Cat1"], kept.Teams[0].Members[0].Better);
    }

    [Fact]
    public void Without_cats_or_classes_there_is_no_team()
    {
        var colony = Colony(Cat(1, [7, 3, 3, 3, 3, 3, 3], collar: "Mage"));
        Assert.Empty(TeamPlanner.Suggest(colony, new TeamOptions(Basic)).Teams);
        Assert.Empty(TeamPlanner.Suggest(Colony(Cat(1, [7, 3, 3, 3, 3, 3, 3])), new TeamOptions(new HashSet<string>())).Teams);
    }

    private const ulong Retired = (ulong)CatStatusBits.Retired;

    [Fact]
    public void Any_boss_weighs_nothing_extra_and_is_not_a_fight()
    {
        var colony = Colony(
            Cat(1, [5, 5, 5, 5, 5, 5, 5], "Fighter", Retired),
            Cat(2, [4, 4, 4, 4, 4, 4, 4], "Colorless", Retired),
            Cat(3, [6, 6, 6, 6, 6, 6, 6], "Mage", Retired),
            Cat(4, [3, 3, 3, 3, 3, 3, 3], "Tank", Retired),
            Cat(5, [7, 3, 3, 3, 3, 3, 3], "Medic", Retired));

        Assert.Same(HouseBosses.Any, HouseBosses.Find("any"));
        Assert.DoesNotContain(HouseBosses.Any, HouseBosses.All);
        Assert.Empty(HouseBosses.Any.Portraits);
        var plain = HouseDefence.Suggest(colony);
        var any = HouseDefence.Suggest(colony, boss: HouseBosses.Any);
        Assert.Equal(plain.Defenders.Select(d => d.Cat.Id), any.Defenders.Select(d => d.Cat.Id));
        Assert.Equal(plain.Score, any.Score);
        Assert.All(any.Defenders, d => Assert.Equal(0, d.Boss.Points));
    }

    [Fact]
    public void A_hard_hitter_goes_before_a_second_healer()
    {
        // The healers have better stats and passives, but two of them leave the team short of damage against 400 health.
        var abilities = new Dictionary<string, AbilityInfo>
        {
            ["Smash"] = new("Smash", "Smash", null, null, null, null, AbilityFunction.Damage) { Attack = new(12, DamageScale.None, Mana: 5) },
            ["Mend"] = new("Mend", "Mend", null, null, null, null, AbilityFunction.Heal),
        };
        var colony = Colony(abilities,
            Cat(1, [5, 5, 5, 5, 5, 5, 5], "Fighter", Retired, abilities: ["Smash"]), Cat(2, [5, 5, 5, 5, 5, 5, 5], "Hunter", Retired, abilities: ["Smash"]),
            Cat(3, [6, 6, 6, 6, 6, 6, 6], "Medic", Retired, abilities: ["Mend"]), Cat(4, [6, 6, 6, 6, 6, 6, 6], "Medic", Retired, abilities: ["Mend"]),
            Cat(5, [5, 5, 5, 5, 5, 5, 5], "Colorless", Retired, abilities: ["Smash"]));

        List<long> Team(HouseDefenceWeights w) => [.. HouseDefence.Suggest(colony, weights: w).Defenders.Select(d => d.Cat.Id.Value).Order()];
        Assert.Equal([1, 2, 3, 4], Team(new HouseDefenceWeights(Damage: 0)));
        Assert.Equal([1, 2, 3, 5], Team(HouseDefenceWeights.Default));

        var result = HouseDefence.Suggest(colony);
        Assert.Equal(400, result.BossHealth);
        Assert.Equal(result.Score, result.Defenders.Sum(d => d.Score) + result.RoleBonus + result.DamageBonus, 9);
        Assert.Contains("damage a turn against 400 health", HouseBossGuide.Summary(result, HouseBosses.Any, true), StringComparison.Ordinal);
        Assert.DoesNotContain("damage a turn", HouseBossGuide.Summary(HouseDefence.Suggest(colony, weights: new HouseDefenceWeights(WeighAbilities: false)), HouseBosses.Any, false), StringComparison.Ordinal);
    }

    [Fact]
    public void House_boss_picks_the_four_retired_cats_with_the_highest_fight_score()
    {
        // Cat 6 is the strongest but not retired; cat 7 is retired but dead.
        var colony = Colony(
            Cat(1, [5, 5, 5, 5, 5, 5, 5], "Fighter", Retired),          // 35 + collar STR 2 = 37
            Cat(2, [4, 4, 4, 4, 4, 4, 4], "Colorless", Retired, levelling: [3, 3, 0, 0, 0, 0, 0]), // 28 + 6 = 34
            Cat(3, [6, 6, 6, 6, 6, 6, 6], "Mage", Retired, injuryStats: [0, 0, -4, 0, 0, 0, 0]), // 42 - 4 + 2 = 40
            Cat(4, [3, 3, 3, 3, 3, 3, 3], "Tank", Retired, level: 2),   // 21 + 2 = 23
            Cat(5, [3, 3, 3, 3, 3, 3, 3], "Tank", Retired, level: 5),   // 23, higher level
            Cat(6, [9, 9, 9, 9, 9, 9, 9]),
            Cat(7, [9, 9, 9, 9, 9, 9, 9], "Fighter", Retired | (ulong)CatStatusBits.Dead));

        var result = HouseDefence.Suggest(colony, weights: new HouseDefenceWeights(WeighAbilities: false));

        Assert.Equal(5, result.Candidates);
        Assert.Equal([3, 1, 2, 5], result.Defenders.Select(d => d.Cat.Id.Value));
        Assert.Equal([40, 37, 34, 23], result.Defenders.Select(d => d.StatScore));
        Assert.Equal(4, Assert.Single(result.Reserves).Cat.Id.Value);
        Assert.Equal(134.0, result.Score);
        Assert.Equal(2, result.Defenders[0].Stats[StatKind.Constitution]);
        Assert.Equal("Mage", result.Defenders[0].Class?.Id);
        Assert.Null(result.Defenders[2].Class);
    }

    [Fact]
    public void Super_retired_cats_cannot_defend_the_house_again()
    {
        // Cat 1 beat a house boss (house_boss_kills = [0]): Super Retired, left out however strong it is.
        var veteran = ColonyTests.Cat(1, b => { b.Flags = Owned | Retired; b.Collar = "Tank"; b.Heritable = [9, 9, 9, 9, 9, 9, 9]; b.BossKills = [0]; });
        var colony = Colony(veteran, Cat(2, [4, 4, 4, 4, 4, 4, 4], "Mage", Retired), Cat(3, [3, 3, 3, 3, 3, 3, 3], "Tank", Retired));

        var result = HouseDefence.Suggest(colony);

        Assert.True(HouseDefence.IsSuperRetired(colony.Cats[new CatId(1)]));
        Assert.False(HouseDefence.CanDefend(colony.Cats[new CatId(1)]));
        Assert.Equal((2, 1), (result.Candidates, result.SuperRetired));
        Assert.DoesNotContain(result.Defenders.Concat(result.Reserves), d => d.Cat.Id.Value == 1);
    }

    [Fact]
    public void House_boss_warns_about_breeders_and_handles_no_retired_cats()
    {
        var colony = Colony(Cat(1, [5, 5, 5, 5, 5, 5, 5], "Fighter", Retired), Cat(2, [5, 5, 5, 5, 5, 5, 5]));

        var result = HouseDefence.Suggest(colony, new HashSet<CatId> { new(1) });

        Assert.Contains(Assert.Single(result.Defenders).Notes, n => n.Brief == "Good breeder");
        Assert.Empty(HouseDefence.Suggest(Colony(Cat(1, [5, 5, 5, 5, 5, 5, 5]))).Defenders);
    }

    [Fact]
    public void House_boss_counts_abilities_upgrades_passives_and_disorders()
    {
        var abilities = new Dictionary<string, AbilityInfo>
        {
            ["Hit"] = new("Hit", "Hit", null, "Fighter", null, Functions: AbilityFunction.Damage),
            ["Hit2"] = new("Hit2", "Hit+", null, "Fighter", "Hit", Functions: AbilityFunction.Damage),
        };
        var colony = Colony(abilities, Cat(1, [5, 5, 5, 5, 5, 5, 5], "Colorless", Retired,
            abilities: ["Hit", "Hit2", "Unknown"], passives: [("A", 1), ("B", 2)], disorders: [("Paranoia", 1)]));

        var d = Assert.Single(HouseDefence.Suggest(colony).Defenders);

        // 3 actives × 1.5 + 1 upgraded × 1.5 + 2 passives × 2 + 1 passive level × 1 − 1 disorder × 2 = 9.
        Assert.Equal(9.0, d.AbilityScore, 9);
        Assert.Equal(35 + 9.0, d.Score, 9);
        Assert.Equal(TeamRole.None, d.Roles);
    }

    [Fact]
    public void House_boss_prefers_a_team_with_front_line_healer_and_ranged_damage()
    {
        // Four Fighters have the highest own scores (40, 39, 38, 37); a Cleric (35) and a Hunter (34) cover the other roles.
        var colony = Colony((IReadOnlyDictionary<string, AbilityInfo>?)null,
            Cat(1, [6, 6, 6, 6, 6, 6, 2], "Fighter", Retired, abilities: []),
            Cat(2, [6, 6, 6, 6, 6, 6, 1], "Fighter", Retired, abilities: []),
            Cat(3, [6, 6, 6, 6, 6, 6, 0], "Fighter", Retired, abilities: []),
            Cat(4, [5, 6, 6, 6, 6, 6, 0], "Fighter", Retired, abilities: []),
            Cat(5, [5, 5, 5, 5, 5, 5, 5], "Medic", Retired, abilities: []),
            Cat(6, [5, 5, 5, 5, 5, 5, 4], "Hunter", Retired, abilities: []));

        var mixed = HouseDefence.Suggest(colony);
        var plain = HouseDefence.Suggest(colony, weights: new HouseDefenceWeights(WeighAbilities: false));

        // 40 + 39 + 35 + 34 + 3 roles × 5 = 163 beats 40 + 39 + 38 + 37 + 5 = 159 and 40 + 39 + 38 + 35 + 10 = 162.
        Assert.Equal([1, 2, 5, 6], mixed.Defenders.Select(d => d.Cat.Id.Value).Order());
        Assert.Equal(163.0, mixed.Score, 9);
        Assert.Equal(159.0, mixed.StrongestFourScore, 9);
        Assert.Equal(HouseDefence.AllRoles, mixed.Covered);
        Assert.Equal(TeamRole.None, mixed.Missing);
        Assert.Contains(mixed.Defenders.Single(d => d.Cat.Id.Value == 5).Notes, n => n.Brief == "Role" && n.Text.StartsWith("The team's only healer", StringComparison.Ordinal));
        Assert.Equal([1, 2, 3, 4], plain.Defenders.Select(d => d.Cat.Id.Value));
    }

    [Fact]
    public void House_boss_takes_a_role_from_an_ability_not_only_from_the_class()
    {
        var abilities = new Dictionary<string, AbilityInfo> { ["Mend"] = new("Mend", "Mend", null, "Medic", null, Functions: AbilityFunction.Heal) };
        var colony = Colony(abilities, Cat(1, [5, 5, 5, 5, 5, 5, 5], "Fighter", Retired, abilities: ["Mend"]));

        var d = Assert.Single(HouseDefence.Suggest(colony).Defenders);

        Assert.Equal(TeamRole.FrontLine | TeamRole.Healer, d.Roles);
        Assert.Contains("Mend: healer", d.RoleReasons);
    }

    // A Cleric with stat weights (the shared Medic above has none, so it would never be suggested).
    private static readonly ClassInfo Cleric = new("Medic", "Cleric", new Dictionary<StatKind, int> { [StatKind.Charisma] = 2 }, [], false);

    private static readonly Dictionary<string, AbilityInfo> ClericAbilities = new()
    {
        ["Mend"] = new("Mend", "Mend", null, "Medic", null),
        ["Mend2"] = new("Mend2", "Mend+", null, null, "Mend"),                             // upgraded: class from its base
        ["Cure"] = new("Cure", "Cure", null, "Colorless", null, Functions: AbilityFunction.Heal), // another class, but it heals
        ["Hit"] = new("Hit", "Hit", null, "Fighter", null, Functions: AbilityFunction.Damage),
    };

    private static readonly Dictionary<string, PassiveInfo> ClericPassives = new()
    {
        ["Grace"] = new("Grace", "Grace", "Medic", false, new Dictionary<int, string>()),
        ["Paranoia"] = new("Paranoia", "Paranoia", "Disorder", true, new Dictionary<int, string>()),
    };

    private static ColonyModel ClericColony(params CatRecord[] records)
    {
        var pedigree = records.Select(r => new PedigreeEntry(r.Id, null, null, 0)).ToList();
        var house = records.Select(r => new HouseAssignment(r.Id, "Floor1_Large", 0, 0, 0));
        return ColonyModel.Build(ColonyTests.Snapshot(records, pedigree, house), new ClassCatalog([Fighter, Cleric, None], ClericAbilities, ClericPassives));
    }

    [Fact]
    public void A_cat_with_cleric_abilities_leans_to_cleric_rather_than_its_best_stat_class()
    {
        // STR 7 makes it a Fighter on stats alone (7 against Cleric's CHA 6); its own Cleric spell adds 1.5 to Cleric: 7.5.
        var colony = ClericColony(Cat(1, [7, 3, 3, 3, 3, 6, 3], abilities: ["Mend"]));
        var both = new HashSet<string> { "Fighter", "Medic" };

        var weighed = Assert.Single(TeamPlanner.Suggest(colony, new TeamOptions(both, Size: 1)).Teams[0].Members);
        var statsOnly = Assert.Single(TeamPlanner.Suggest(colony, new TeamOptions(both, Size: 1, Abilities: new TeamAbilityWeights(WeighAbilities: false))).Teams[0].Members);

        Assert.Equal(("Medic", 7.5), (weighed.Class.Id, weighed.Total));
        Assert.Equal(6.0, weighed.Candidate.Score, 9);
        Assert.Contains(weighed.Notes, n => n.Brief == "Abilities fit" && n.Text.Contains("Mend (Cleric) +1.5", StringComparison.Ordinal));
        Assert.Contains("abilities +1.5", weighed.Explain(), StringComparison.Ordinal);
        Assert.Equal(("Fighter", 7.0), (statsOnly.Class.Id, statsOnly.Total));
        Assert.DoesNotContain(statsOnly.Notes, n => n.Brief is "Abilities fit" or "Other class abilities");
    }

    [Fact]
    public void Class_abilities_upgrades_passives_and_role_matches_count_but_disorders_and_other_classes_do_not()
    {
        var colony = ClericColony(Cat(1, [5, 5, 5, 5, 5, 5, 5], abilities: ["Mend2", "Cure", "Hit", "Unknown"], passives: [("Grace", 1), ("Paranoia", 1)]));
        var cat = colony.Cats.Values.Single();

        var cleric = TeamPlanner.AbilityFit(cat, Cleric, colony.Catalog, TeamAbilityWeights.Default);
        var fighter = TeamPlanner.AbilityFit(cat, Fighter, colony.Catalog, TeamAbilityWeights.Default);

        // Mend+ (Cleric via Mend) 1.5 + Grace (Cleric passive) 1.5 + Cure heals, which suits a Cleric's healer role, 0.5.
        Assert.Equal(3.5, cleric.Bonus, 9);
        Assert.Equal(["Mend+", "Grace"], cleric.Own);
        Assert.Contains("Cure suits healer +0.5", cleric.Parts);
        // Fighter: only Hit. A heal does not suit a front-line class.
        Assert.Equal(1.5, fighter.Bonus, 9);
        Assert.Equal(["Hit"], fighter.Own);
        Assert.Same(ClassAbilityFit.None, TeamPlanner.AbilityFit(cat, Cleric, colony.Catalog, new TeamAbilityWeights(WeighAbilities: false)));
    }

    [Fact]
    public void A_member_whose_own_class_is_not_ticked_is_told_about_its_other_abilities()
    {
        var colony = ClericColony(Cat(1, [7, 3, 3, 3, 3, 6, 3], abilities: ["Mend"]));

        var m = Assert.Single(TeamPlanner.Suggest(colony, new TeamOptions(new HashSet<string> { "Fighter" })).Teams[0].Members);

        Assert.Equal("Fighter", m.Class.Id);
        Assert.Contains(m.Notes, n => n.Brief == "Other class abilities" && n.Text.Contains("Cleric: Mend", StringComparison.Ordinal));
    }

    private static HouseBossProfile Boss(string id) => HouseBosses.Find(id)!;

    private static readonly Dictionary<string, AbilityInfo> BossAbilities = new()
    {
        ["Fireball"] = new("Fireball", "Fireball", null, "Mage", null, Functions: AbilityFunction.Damage | AbilityFunction.RangedDamage)
            { Elements = new HashSet<string> { "Fire", "Explosion" }, Effects = new HashSet<string> { "Burn" } },
        ["Fireball2"] = new("Fireball2", "Fireball+", null, null, "Fireball", Functions: AbilityFunction.Damage | AbilityFunction.RangedDamage)
            { Elements = new HashSet<string> { "Fire" } },
        ["Flame"] = new("Flame", "Flame", null, "Mage", null, Functions: AbilityFunction.Damage) { Elements = new HashSet<string> { "Fire" } },
        ["WarmUp"] = new("WarmUp", "Warm Up", null, "Medic", null, Functions: AbilityFunction.Heal) { Elements = new HashSet<string> { "Fire" } },
        ["Splash"] = new("Splash", "Splash", null, "Mage", null, Functions: AbilityFunction.Damage) { Elements = new HashSet<string> { "Water" }, Knockback = true },
        ["EatRock"] = new("EatRock", "Eat Rock", null, "Tank", null),
        ["EatRock2"] = new("EatRock2", "Eat Rock+", null, null, "EatRock"),
    };

    private static readonly Dictionary<string, PassiveInfo> BossPassives = new()
    {
        ["MountainForm"] = new("MountainForm", "Mountain Form", "Tank", false, new Dictionary<int, string>()),
    };

    [Fact]
    public void Against_pyrophina_fire_damage_counts_against_and_water_and_mountain_form_for()
    {
        var colony = Colony(BossAbilities, BossPassives,
            Cat(1, [5, 5, 5, 5, 5, 5, 5], "Mage", Retired, abilities: ["Fireball", "Fireball2", "Flame", "WarmUp"]),
            Cat(2, [5, 5, 5, 5, 5, 5, 5], "Tank", Retired, abilities: ["Splash"], passives: [("MountainForm", 1)]));
        var boss = Boss("pyrophina");
        var mage = colony.Cats.Values.Single(c => c.Id.Value == 1);
        var tank = colony.Cats.Values.Single(c => c.Id.Value == 2);

        var fire = HouseBosses.Fit(mage, null, boss, colony.Catalog);
        var water = HouseBosses.Fit(tank, null, boss, colony.Catalog);

        // Fire −3 counts at most two damaging abilities (the heal Warm Up is left out): −6; Burn −2 once (Fireball).
        Assert.Equal(-8, fire.Points, 9);
        Assert.Contains("Fireball, Fireball+ (Fire) -6", fire.Parts);
        Assert.DoesNotContain(fire.Parts, p => p.Contains("Warm Up", StringComparison.Ordinal));
        Assert.Empty(fire.Helps);
        // Water +3, Mountain Form +4, and its knockback −1 (she is immune to knockback).
        Assert.Equal(6, water.Points, 9);
        Assert.Contains(water.Helps, h => h.StartsWith("Mountain Form:", StringComparison.Ordinal));
        Assert.Contains(water.Hurts, h => h.Contains("immune to knockback", StringComparison.Ordinal));
    }

    [Fact]
    public void A_boss_changes_the_team_and_a_stat_weight_and_class_count()
    {
        // Cat 1 is the stronger on stats, cat 2 eats rocks; Zaratana wants Eat Rock (+4 for the upgrade too) and a Tank (+1).
        var colony = Colony(BossAbilities, BossPassives,
            Cat(1, [7, 7, 7, 7, 7, 7, 7], "Fighter", Retired, abilities: []),
            Cat(2, [6, 6, 6, 6, 6, 6, 6], "Tank", Retired, abilities: ["EatRock2"]));

        var plain = HouseDefence.Suggest(colony, weights: new HouseDefenceWeights(Role: 0), boss: null);
        var zaratana = HouseDefence.Suggest(colony, weights: new HouseDefenceWeights(Role: 0), boss: Boss("zaratana"));

        Assert.Equal(1, plain.Defenders[0].Cat.Id.Value);
        var eater = zaratana.Defenders.Single(d => d.Cat.Id.Value == 2);
        Assert.Equal(1, eater.Rank);
        // 42 stats + Tank collar CON 2 + 1.5 ability + 1.5 upgraded + Eat Rock 4 + Tank 1 = 52.
        Assert.Equal(52, eater.Score, 9);
        Assert.Contains("against the boss +5", eater.Explain(), StringComparison.Ordinal);
        Assert.Contains(eater.Notes, n => n.Brief == "Against this boss" && n.Kind == ReasonKind.Good);
        Assert.Same(BossFit.None, plain.Defenders[0].Boss);

        // C-800 counts CON 1.5 times: 49 + Fighter collar STR 2, plus 0.5 × CON 7.
        var c800 = HouseDefence.Suggest(colony, weights: new HouseDefenceWeights(Role: 0), boss: Boss("terminator_1"));
        Assert.Equal(51 + 3.5, c800.Defenders.Single(d => d.Cat.Id.Value == 1).Score, 9);
    }

    [Fact]
    public void A_boss_can_weigh_a_role_more()
    {
        // Pyrophina vs Zaratana: a healer is worth 10, not the usual 5.
        var colony = Colony(Cat(1, [5, 5, 5, 5, 5, 5, 5], "Medic", Retired, abilities: []));

        var r = HouseDefence.Suggest(colony, boss: Boss("pyrophina_vs_zaratana"));

        Assert.Equal(TeamRole.Healer, r.Covered);
        Assert.Equal(10, r.RoleBonus, 9);
    }

    [Fact]
    public void Every_house_boss_fight_has_a_profile_with_a_source()
    {
        Assert.Equal(9, HouseBosses.All.Count);
        Assert.Equal(9, HouseBosses.All.Select(b => b.Id).Distinct().Count());
        Assert.All(HouseBosses.All, b =>
        {
            Assert.StartsWith("wiki:", b.Source, StringComparison.Ordinal);
            Assert.NotEmpty(b.Counters);
            Assert.All(b.Counters, c => Assert.False(string.IsNullOrWhiteSpace(c.Why)));
        });
        Assert.Null(HouseBosses.Find("nobody"));
    }

    [GameInstalledFact]
    public void House_boss_profiles_match_the_game_data()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var catalog = GameCatalog.Load(gpak);
        var fights = GonParser.Parse(gpak.ReadText("data/house_boss_info.gon"), lenient: true).Entries.Select(e => e.Key).ToHashSet();

        Assert.Equal(fights.Order(), HouseBosses.All.Select(b => b.Id).Order());
        foreach (var c in HouseBosses.All.SelectMany(b => b.Counters))
        {
            switch (c.Kind)
            {
                case CounterKind.Ability:
                    Assert.NotNull(catalog.Ability(c.Value));
                    break;
                case CounterKind.Passive:
                    Assert.NotNull(catalog.Passive(c.Value));
                    break;
                case CounterKind.Class:
                    Assert.Contains(catalog.Classes, k => k.Id == c.Value);
                    break;
            }
        }

        // Every boss has a portrait, and each one exists in swfs/portraits.swf.
        var icons = CatManager.GameData.CatArt.GameIconLibrary.Load(gpak);
        Assert.All(HouseBosses.All, b => Assert.NotEmpty(b.Portraits));
        Assert.All(HouseBosses.All.SelectMany(b => b.Portraits), p => Assert.True(icons.Has(CatManager.GameData.CatArt.GameIconKind.Portrait, p), p));

        // Elements, effects and knockback are read from the abilities' damage blocks.
        var fireball = catalog.Ability("Fireball")!;
        Assert.Contains("Fire", fireball.Elements);
        Assert.Contains("Burn", fireball.Effects);
        var surf = catalog.Ability("Surf")!;
        Assert.Contains("Water", surf.Elements);
        Assert.True(surf.Knockback);
    }

    [GameInstalledFact]
    public void Ability_functions_are_read_from_the_game_data()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));

        Assert.True(catalog.Ability("RangedHeal")!.Functions.HasFlag(AbilityFunction.Heal));
        Assert.True(catalog.Ability("RangedHeal2")!.Functions.HasFlag(AbilityFunction.Heal));
        Assert.True(catalog.Ability("RangedHeal2")!.IsUpgraded);
        Assert.True(catalog.Ability("Dash")!.Functions.HasFlag(AbilityFunction.Damage));
        Assert.False(catalog.Ability("Dash")!.IsUpgraded);
    }

    [GameInstalledFact]
    public async Task The_saves_team_uses_each_collarless_cat_at_home_once()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var colony = ColonyModel.Build(snapshot, GameCatalog.Load(GpakArchive.Open(GameInstall.Package!)));
        var basic = colony.Catalog.Classes.Where(c => !c.Advanced).Select(c => c.Id).ToHashSet();

        var result = TeamPlanner.Suggest(colony, new TeamOptions(basic));

        var best = result.Teams[0];
        Assert.Equal(Math.Min(TeamPlanner.MaxTeamSize, result.Candidates.Count), best.Members.Count);
        Assert.Equal(best.Members.Count, best.Members.Select(m => m.Cat.Id).Distinct().Count());
        Assert.All(best.Members, m => Assert.True(ClassAdvisor.CanTakeClass(m.Cat)));
        Assert.All(best.Members, m => Assert.False(m.Class.Advanced));

        var house = HouseDefence.Suggest(colony);
        Assert.Equal(Math.Min(HouseDefence.PartySize, house.Candidates), house.Defenders.Count);
        Assert.All(house.Defenders.Concat(house.Reserves), d => Assert.True(HouseDefence.CanDefend(d.Cat)));
        Assert.True(house.Defenders.Zip(house.Defenders.Skip(1)).All(p => p.First.Score >= p.Second.Score));
    }
}
