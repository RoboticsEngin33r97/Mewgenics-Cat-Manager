using CatManager.Breeding.Inheritance;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public sealed class InheritanceTests
{
    private const double Eps = 1e-12;

    // ---- Rule formulas ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(20, 120.0 / 220)]
    [InlineData(100, 200.0 / 300)]
    [InlineData(-20, 100.0 / 220)]
    public void Higher_stat_chance_follows_the_wiki_formula(int s, double expected) =>
        Assert.Equal(expected, BreedingRules.HigherStatChance(s), Eps);

    [Fact]
    public void Wiki_table_example_two_favoured_stats_at_stimulation_20_is_29_75_percent() =>
        Assert.Equal(0.2975, Math.Pow(BreedingRules.FavouredStatChance(20), 2), 4);

    [Fact]
    public void Ability_attempts_become_certain_at_the_documented_stimulation()
    {
        Assert.Equal(0.2, BreedingRules.FirstActiveChance(0), Eps);
        Assert.Equal(1, BreedingRules.FirstActiveChance(32), Eps);
        Assert.True(BreedingRules.FirstActiveChance(31) < 1);
        Assert.Equal(1, BreedingRules.SecondActiveChance(196), Eps);
        Assert.True(BreedingRules.SecondActiveChance(195) < 1);
        Assert.Equal(1, BreedingRules.PassiveChance(95), Eps);
        Assert.Equal(0, BreedingRules.FirstActiveChance(-50), Eps);
    }

    [Theory]
    [InlineData(0.0, 0.02)]
    [InlineData(0.2, 0.02)]
    [InlineData(0.5, 0.14)]
    [InlineData(1.0, 0.34)]
    public void Inbreeding_disorder_chance(double coi, double expected) =>
        Assert.Equal(expected, BreedingRules.InbreedingDisorderChance(coi), 10);

    [Theory]
    [InlineData(0.05, 0)]
    [InlineData(0.06, 0.09)]
    [InlineData(0.5, 0.75)]
    [InlineData(0.7, 1)]
    public void New_birth_defect_chance(double coi, double expected) =>
        Assert.Equal(expected, BreedingRules.NewBirthDefectChance(coi), 10);

    [Fact]
    public void Part_contest_formulas()
    {
        Assert.Equal(0.5, BreedingRules.MutationOverOrdinary(0), Eps);
        Assert.Equal(0.75, BreedingRules.MutationOverOrdinary(200), Eps);
        Assert.Equal(0.5, BreedingRules.OrdinaryOverDefect(0, 0), Eps);
        // S = 20, I = 37.5 %: x = 20 − 75 = −55 → 0.5 + 0.5·(−55/255).
        Assert.Equal(0.5 + 0.5 * -55.0 / 255, BreedingRules.OrdinaryOverDefect(20, 0.375), Eps);
        Assert.Equal(0.5 + 0.5 * (20 - 55.0) / (200 + 20 + 55), BreedingRules.MutationOverDefect(20, 0.375), Eps);
    }

    [Fact]
    public void Twin_chance_is_fertility_product_minus_one() =>
        Assert.Equal(0.5625, BreedingRules.TwinChance(1.25, 1.25), Eps);

    // ---- Analytical engine ---------------------------------------------------------------------------------------

    [Fact]
    public void Stats_take_one_parents_value_and_never_average()
    {
        var a = Parent(1, stats: new StatBlock(7, 3, 5, 5, 5, 5, 5));
        var b = Parent(2, stats: new StatBlock(3, 7, 5, 5, 5, 5, 5));
        var p = InheritanceCalculator.Predict(a, b, new BreedingConditions(20, 0));
        var str = p.Stats[0];
        Assert.Equal(120.0 / 220, str.ChanceFromA, Eps);
        Assert.Equal(7 * 120.0 / 220 + 3 * 100.0 / 220, str.Expected, Eps);
        Assert.Equal(120.0 / 220, str.ChanceAtLeast(6), Eps);
        Assert.Equal(1, str.ChanceAtLeast(3), Eps);
        Assert.Equal(0, str.ChanceAtLeast(8), Eps);
        Assert.Equal(1, p.TotalBaseStats.Values.Sum(), 12);
        Assert.Equal(p.Stats.Sum(s => s.Expected), p.ExpectedTotal, 10);
        Assert.Equal([31, 35, 39], p.TotalBaseStats.Keys.Order());
    }

    [Fact]
    public void Single_active_of_one_parent()
    {
        var a = Parent(1, actives: [Ab("X", collarless: true)]);
        var b = Parent(2);
        var p = InheritanceCalculator.Predict(a, b, new BreedingConditions(0, 0));
        // Parent A chosen half the time; two attempts at 20 % and 2 %.
        Assert.Equal(1 - (1 - 0.2 * 0.5) * (1 - 0.02 * 0.5), Assert.Single(p.Actives).Chance, Eps);
        Assert.Equal(p.Actives[0].Chance, p.AnyActiveChance, Eps);
    }

    [Fact]
    public void Stimulation_forces_the_parent_with_class_abilities()
    {
        Assert.Equal(0.75, InheritanceCalculator.ChooseA(50, true, false), Eps);
        Assert.Equal(0.25, InheritanceCalculator.ChooseA(50, false, true), Eps);
        Assert.Equal(0.5, InheritanceCalculator.ChooseA(50, true, true), Eps);
        Assert.Equal(1, InheritanceCalculator.ChooseA(100, true, false), Eps);
    }

    [Fact]
    public void An_ability_both_parents_have_is_counted_once()
    {
        var a = Parent(1, actives: [Ab("X")]);
        var b = Parent(2, actives: [Ab("X")]);
        var p = InheritanceCalculator.Predict(a, b, new BreedingConditions(0, 0));
        var x = Assert.Single(p.Actives);
        Assert.Equal(Origin.Both, x.Origin);
        Assert.Equal(1 - 0.8 * 0.98, x.Chance, Eps);
    }

    [Fact]
    public void Skill_share_is_not_passed_by_the_normal_attempt_and_skill_share_plus_guarantees_the_other_passive()
    {
        var a = Parent(1, passives: [Pas(HeritablePassive.SkillShareId, 1)]);
        var b = Parent(2, passives: [Pas("Y", 1)]);
        var p = InheritanceCalculator.Predict(a, b, new BreedingConditions(0, 0));
        Assert.Equal(0, p.Passives.Single(t => t.Id == HeritablePassive.SkillShareId).Chance, Eps);
        Assert.Equal(0.05 * 0.5, p.Passives.Single(t => t.Id == "Y").Chance, Eps);

        // Skill Share+ passes the bearer's OTHER passive (wiki, birth step 2), not the other parent's.
        var plusAlone = Parent(1, passives: [Pas(HeritablePassive.SkillShareId, 2)]);
        var q = InheritanceCalculator.Predict(plusAlone, b, new BreedingConditions(0, 0));
        Assert.Equal(0.05 * 0.5, q.Passives.Single(t => t.Id == "Y").Chance, Eps);

        // Bearer has Skill Share+ and X. S = 0: each parent 50 %, A(X) = 0.05·0.5·0.5, A(Y) = 0.05·0.5.
        // P(X) = A(X) + 1·(1 − A), since a passive from the normal attempt replaces the guaranteed one.
        var plus = Parent(1, passives: [Pas(HeritablePassive.SkillShareId, 2), Pas("X", 1)]);
        var r = InheritanceCalculator.Predict(plus, b, new BreedingConditions(0, 0));
        const double ax = 0.05 * 0.25, ay = 0.05 * 0.5;
        Assert.Equal(ax + (1 - ax - ay), r.Passives.Single(t => t.Id == "X").Chance, Eps);
        Assert.Equal(ay, r.Passives.Single(t => t.Id == "Y").Chance, Eps);
        Assert.Equal(1, r.AnyPassiveChance, Eps);
    }

    [Fact]
    public void Both_parents_with_skill_share_plus_pass_only_the_fathers_other_passive()
    {
        var mother = Parent(1, Sex.Female, passives: [Pas(HeritablePassive.SkillShareId, 2), Pas("M", 1)]);
        var father = Parent(2, Sex.Male, passives: [Pas(HeritablePassive.SkillShareId, 2), Pas("F", 1)]);
        var p = InheritanceCalculator.Predict(mother, father, new BreedingConditions(0, 0));
        const double each = 0.05 * 0.25;
        Assert.Equal(each + (1 - 2 * each), p.Passives.Single(t => t.Id == "F").Chance, Eps);
        Assert.Equal(each, p.Passives.Single(t => t.Id == "M").Chance, Eps);
    }

    [Fact]
    public void Skill_share_plus_rules_agree_with_monte_carlo()
    {
        var mother = Parent(1, Sex.Female, passives: [Pas(HeritablePassive.SkillShareId, 2), Pas("M", 1)]);
        var father = Parent(2, Sex.Male, passives: [Pas("F", 1), Pas("G", 1)]);
        var c = new BreedingConditions(40, 0);
        var exact = InheritanceCalculator.Predict(mother, father, c);
        var sim = KittenSimulator.Run(mother, father, c, 200_000, seed: 7);
        foreach (var t in exact.Passives)
        {
            var got = sim.Passives.GetValueOrDefault(t.Id);
            var se = Math.Sqrt(Math.Max(t.Chance * (1 - t.Chance), 1e-9) / 200_000);
            Assert.True(Math.Abs(got - t.Chance) < 5 * se + 1e-9, $"{t.Id}: exact {t.Chance}, simulated {got}");
        }
    }

    [Fact]
    public void Disorders_are_independent_not_exclusive()
    {
        var a = Parent(1, disorders: [Pas("D1", 1)]);
        var b = Parent(2, disorders: [Pas("D2", 1)]);
        var p = InheritanceCalculator.Predict(a, b, new BreedingConditions(0, 0.5));
        Assert.Equal(0.15, p.Disorders.Single(d => d.Id == "D1").Chance, Eps);
        Assert.Equal(0.15, p.Disorders.Single(d => d.Id == "D2").Chance, Eps);
        Assert.Equal(0.14 * (1 - 0.15 * 0.15), p.InbreedingDisorderChance, 12);
        Assert.Equal(1 - 0.85 * 0.85 * 0.86, p.AnyDisorderChance, 12);
    }

    [Fact]
    public void Pairs_are_mixed_by_symmetry_and_outcomes_sum_to_one()
    {
        var a = Parent(1, parts: new() { [(PartGroup.Eyes, PartSide.Left)] = V(MutationGroup.Eyes, 400, PartKind.Mutation) });
        var b = Parent(2);
        var c = new BreedingConditions(0, 0.3);
        var p = InheritanceCalculator.Predict(a, b, c);
        foreach (var part in p.Parts)
        {
            Assert.Equal(1, part.Outcomes.Sum(o => o.Chance), 12);
        }

        var eyes = p.Parts.Single(x => x.Group == PartGroup.Eyes);
        var r = 0.2 / 11;
        var d = BreedingRules.NewBirthDefectChance(0.3) / 10;
        // Left side: 50/50 mutation vs ordinary at S = 0; right side always ordinary; then left or right is copied.
        Assert.Equal(0.5 * 0.5 * (1 - r) * (1 - d), eyes.Outcomes.Single(o => o.Kind == PartKind.Mutation).Chance, 12);
    }

    [Fact]
    public void Analytical_engine_and_monte_carlo_agree()
    {
        var a = Parent(1, Sex.Female, new StatBlock(7, 3, 6, 2, 5, 4, 6),
            actives: [Ab("A1", true), Ab("A2"), Ab("A3")], passives: [Pas("P1", 1), Pas("P2", 1)], disorders: [Pas("D1", 1), Pas("D2", 1)],
            parts: new()
            {
                [(PartGroup.Head, PartSide.Whole)] = V(MutationGroup.Head, 700, PartKind.BirthDefect),
                [(PartGroup.Ears, PartSide.Left)] = V(MutationGroup.Ears, 350, PartKind.Mutation),
                [(PartGroup.Tail, PartSide.Whole)] = V(MutationGroup.Tail, 320, PartKind.Mutation),
            });
        var b = Parent(2, Sex.Male, new StatBlock(4, 6, 6, 5, 2, 7, 3),
            actives: [Ab("B1", true), Ab("A2")], passives: [Pas("P3", 1)], disorders: [Pas("D1", 1)],
            parts: new()
            {
                [(PartGroup.Tail, PartSide.Whole)] = V(MutationGroup.Tail, 710, PartKind.BirthDefect),
                [(PartGroup.Body, PartSide.Whole)] = V(MutationGroup.Body, 330, PartKind.Mutation),
            });
        var c = new BreedingConditions(15, 0.25, [Pas("D1", 1), Pas("X1", 1), Pas("X2", 1), Pas("X1", 1)]);
        var p = InheritanceCalculator.Predict(a, b, c);
        const int n = 400_000;
        var sim = KittenSimulator.Run(a, b, c, n, seed: 7);
        Assert.Equal(n, sim.Samples);

        static void Close(double expected, double observed)
        {
            // 5 standard errors of a binomial proportion.
            var tol = 5 * Math.Sqrt(Math.Max(expected * (1 - expected), 1e-6) / n) + 1e-9;
            Assert.InRange(observed, expected - tol, expected + tol);
        }

        Close(p.AnyActiveChance, sim.AnyActive);
        Close(p.AnyPassiveChance, sim.AnyPassive);
        Close(p.AnyDisorderChance, sim.AnyDisorder);
        Close(p.InbreedingDisorderChance, sim.InbreedingDisorder);
        foreach (var t in p.Actives)
        {
            Close(t.Chance, sim.Actives.GetValueOrDefault(t.Id));
        }

        foreach (var t in p.Passives)
        {
            Close(t.Chance, sim.Passives.GetValueOrDefault(t.Id));
        }

        foreach (var t in p.Disorders)
        {
            Close(t.Chance, sim.Disorders.GetValueOrDefault(t.Id));
        }

        foreach (var (k, v) in p.MutatedGroups)
        {
            Close(v, sim.MutatedGroups.GetValueOrDefault(k));
        }

        foreach (var (total, chance) in p.TotalBaseStats)
        {
            Close(chance, sim.TotalBaseStats.GetValueOrDefault(total));
        }

        for (var i = 0; i < p.Stats.Count; i++)
        {
            var st = p.Stats[i];
            if (st.FromA != st.FromB)
            {
                Close(st.ChanceFromA, sim.StatValues[i].GetValueOrDefault(st.FromA));
            }
        }

        foreach (var part in p.Parts)
        {
            foreach (var o in part.Outcomes)
            {
                Close(o.Chance, sim.Parts[part.Group].GetValueOrDefault(o.Key));
            }
        }
    }

    [Fact]
    public void Simulation_can_be_cancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = KittenSimulator.Run(Parent(1), Parent(2), new BreedingConditions(0, 0), 1_000_000, 1, cancellation: cts.Token);
        Assert.True(r.Cancelled);
        Assert.True(r.Samples < 1_000_000);
    }

    [RealSaveFact("steamcampaign01.sav")]
    public async Task Every_kitten_in_the_real_save_has_each_base_stat_of_one_parent()
    {
        var s = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var checkedKittens = 0;
        foreach (var c in s.Cats.Values)
        {
            if (s.Pedigree!.Entries.TryGetValue(c.Id, out var e) && e.ParentA is { } ia && e.ParentB is { } ib
                && s.Cats.TryGetValue(ia, out var pa) && s.Cats.TryGetValue(ib, out var pb))
            {
                checkedKittens++;
                foreach (var k in Enum.GetValues<StatKind>())
                {
                    Assert.Contains(c.Stats.Heritable[k], new[] { pa.Stats.Heritable[k], pb.Stats.Heritable[k] });
                }
            }
        }

        Assert.True(checkedKittens >= 20);
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------

    private static HeritableAbility Ab(string id, bool collarless = false) => new(id, id, collarless);

    private static HeritablePassive Pas(string id, int level) => new(id, id, level, false);

    private static PartVersion V(MutationGroup table, int index, PartKind kind) => new(table, index, kind, $"{table}{index}");

    private static ParentGenetics Parent(
        long id,
        Sex sex = Sex.Female,
        StatBlock? stats = null,
        HeritableAbility[]? actives = null,
        HeritablePassive[]? passives = null,
        HeritablePassive[]? disorders = null,
        Dictionary<(PartGroup, PartSide), PartVersion>? parts = null)
    {
        var all = new Dictionary<(PartGroup Group, PartSide Side), PartVersion>();
        foreach (var key in ParentGenetics.AllParts)
        {
            all[key] = parts is not null && parts.TryGetValue(key, out var v) ? v : V(MutationGroup.Body, 10, PartKind.Ordinary);
        }

        return new ParentGenetics(new CatId(id), $"Cat{id}", sex, stats ?? new StatBlock(5, 5, 5, 5, 5, 5, 5),
            actives ?? [], passives ?? [], disorders ?? [], all, 1.1);
    }
}
