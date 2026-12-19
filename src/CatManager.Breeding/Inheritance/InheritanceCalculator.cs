using CatManager.Core.Models;

namespace CatManager.Breeding.Inheritance;

/// <summary>
/// Exact probabilities for one kitten of two parents under <see cref="BreedingRules"/>. Every event of the rules is
/// independent or enumerated, so no probabilities are added as if they were exclusive. The Monte Carlo simulator
/// (<see cref="KittenSimulator"/>) draws from the same rules and is used to cross-check this class.
/// </summary>
public static class InheritanceCalculator
{
    /// <summary>Exact chances for one kitten of parents <paramref name="a"/> and <paramref name="b"/> in the given room: each stat, the total, every active, passive and disorder, each body part, birth defects, mutated groups and twins (BREEDING_FORMULAS.md §7–§16).</summary>
    public static BreedingPrediction Predict(ParentGenetics a, ParentGenetics b, BreedingConditions conditions)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(conditions);
        var s = conditions.Stimulation;
        var notes = new List<string>();

        var stats = Enum.GetValues<StatKind>().Select(k => Stat(k, a.BaseStats[k], b.BaseStats[k], s)).ToList();
        var total = TotalDistribution(stats);

        var (actives, anyActive) = Actives(a, b, s);
        var (passives, anyPassive) = Passives(a, b, s, notes);
        var (disorders, inbredDisorder, anyDisorder) = Disorders(a, b, conditions);
        var parts = Parts(a, b, conditions);

        double? twins = a.Fertility is { } fa && b.Fertility is { } fb ? BreedingRules.TwinChance(fa, fb) : null;

        if (parts.Any(p => p.Uncertain))
        {
            notes.Add("Some parts could not be classified (game data unavailable); they are split 50/50.");
        }

        if (conditions.InbreedingDisorderPool is null)
        {
            notes.Add("The game's birth-defect disorder pool is unavailable, so the inbreeding disorder is not named.");
        }

        return new BreedingPrediction(a, b, conditions, stats, total, anyActive, BreedingRules.SecondActiveChance(s), actives,
            anyPassive, passives, disorders, inbredDisorder, anyDisorder, parts, BreedingRules.NewBirthDefectChance(conditions.Inbreeding),
            twins, notes, MutatedGroups(parts, conditions.Inbreeding));
    }

    // ---- Stats -------------------------------------------------------------------------------------------------

    /// <summary>Chance of each parent's value for one stat (§7): equal values pass unchanged; otherwise Stimulation favours the higher (S ≥ 0) or lower (S &lt; 0) value with (100+|S|)/(200+|S|).</summary>
    public static StatPrediction Stat(StatKind kind, int fromA, int fromB, int stimulation)
    {
        if (fromA == fromB)
        {
            return new StatPrediction(kind, fromA, fromB, 0.5, 0.5);
        }

        var high = BreedingRules.HigherStatChance(stimulation);
        return fromA > fromB
            ? new StatPrediction(kind, fromA, fromB, high, 1 - high)
            : new StatPrediction(kind, fromA, fromB, 1 - high, high);
    }

    /// <summary>Distribution of the sum of the seven base stats (the stats are drawn independently).</summary>
    public static IReadOnlyDictionary<int, double> TotalDistribution(IReadOnlyList<StatPrediction> stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var dist = new Dictionary<int, double> { [0] = 1 };
        foreach (var st in stats)
        {
            var next = new Dictionary<int, double>();
            foreach (var (sum, p) in dist)
            {
                if (st.FromA == st.FromB)
                {
                    Add(next, sum + st.FromA, p);
                }
                else
                {
                    Add(next, sum + st.FromA, p * st.ChanceFromA);
                    Add(next, sum + st.FromB, p * st.ChanceFromB);
                }
            }

            dist = next;
        }

        return dist.Where(kv => kv.Value > 0).OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    // ---- Abilities ---------------------------------------------------------------------------------------------

    /// <summary>Chance that an attempt picks parent A, given whether each parent has class traits.</summary>
    public static double ChooseA(int stimulation, bool aHasClass, bool bHasClass)
    {
        var force = BreedingRules.ForceClassParentChance(stimulation);
        return (aHasClass, bHasClass) switch
        {
            (true, false) => force + (1 - force) / 2,
            (false, true) => (1 - force) / 2,
            _ => 0.5,
        };
    }

    private static (List<TraitChance>, double) Actives(ParentGenetics a, ParentGenetics b, int s)
    {
        var p1 = BreedingRules.FirstActiveChance(s);
        var p2 = BreedingRules.SecondActiveChance(s);
        var pa = ChooseA(s, a.HasClassActives, b.HasClassActives);
        var q = PickChances(a.Actives.Select(x => x.Id).ToList(), b.Actives.Select(x => x.Id).ToList(), pa);
        var names = a.Actives.Concat(b.Actives).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());

        var result = q.Select(kv =>
        {
            var chance = 1 - (1 - p1 * kv.Value.Chance) * (1 - p2 * kv.Value.Chance);
            var info = names[kv.Key];
            return new TraitChance(kv.Key, info.Name, kv.Value.Origin, chance, info.IsCollarless ? "Collarless" : "");
        }).OrderByDescending(t => t.Chance).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();

        var anyPool = pa * (a.Actives.Count > 0 ? 1 : 0) + (1 - pa) * (b.Actives.Count > 0 ? 1 : 0);
        var any = 1 - (1 - p1 * anyPool) * (1 - p2 * anyPool);
        return (result, any);
    }

    /// <summary>
    /// Passive abilities (birth steps 2 and 4). Step 2: Skill Share+ guarantees the bearer's other passive
    /// (<see cref="BreedingRules.SkillSharePlus"/>). Step 4: one attempt; a Skill Share (any level) or the passive
    /// already inherited in step 2 is skipped, not rerolled. A step-4 passive that is not skipped replaces the
    /// step-2 passive (game bug listed on the wiki). With G(x) the step-2 chance of x, A(x) the step-4 chance of x
    /// and A the total step-4 chance, the two steps being independent: P(x) = A(x) + G(x)·(1 − A).
    /// </summary>
    /// <param name="a">First parent.</param>
    /// <param name="b">Second parent.</param>
    /// <param name="s">Stimulation of the breeding room.</param>
    /// <param name="notes">Receives the assumptions that apply to this pair.</param>
    /// <returns>The chance of each passive and the chance of at least one passive.</returns>
    private static (List<TraitChance>, double) Passives(ParentGenetics a, ParentGenetics b, int s, List<string> notes)
    {
        // Step 2: Skill Share+ guarantees the bearer's other passive.
        var guaranteed = new Dictionary<string, double>();
        var guaranteedFrom = new Dictionary<string, Origin>();
        if (BreedingRules.SkillSharePlus(a, b) is { } plus)
        {
            if (plus.BothHaveIt)
            {
                notes.Add($"Both parents have Skill Share+: the game passes only the father's other passive (bug noted on the wiki); {plus.Donor.Name} is taken as the father.");
            }

            foreach (var p in plus.Pool)
            {
                guaranteed[p.Id] = guaranteed.GetValueOrDefault(p.Id) + 1.0 / plus.Pool.Count;
                guaranteedFrom[p.Id] = ReferenceEquals(plus.Donor, a) ? Origin.ParentA : Origin.ParentB;
            }

            if (plus.Pool.Count > 1)
            {
                notes.Add("The Skill Share+ parent has more than one other passive; the guaranteed one is assumed to be chosen at random (ESTIMATED).");
            }

            if (plus.Pool.Count > 0)
            {
                notes.Add("A passive from the normal attempt replaces the one passed by Skill Share+ (game bug noted on the wiki).");
            }
        }

        // Step 4: one attempt; a Skill Share or the step-2 passive is skipped, not rerolled.
        var pp = BreedingRules.PassiveChance(s);
        var pa = ChooseA(s, a.HasClassPassives, b.HasClassPassives);
        var q = PickChances(a.Passives.Select(x => x.Id).ToList(), b.Passives.Select(x => x.Id).ToList(), pa);
        var all = a.Passives.Concat(b.Passives).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First());

        // A(x) for every passive and A, the chance that the attempt passes any passive at all.
        var attempt = all.ToDictionary(kv => kv.Key,
            kv => kv.Value.IsSkillShare ? 0 : pp * (q.TryGetValue(kv.Key, out var qq) ? qq.Chance : 0));
        var attemptTotal = attempt.Values.Sum();

        var result = new List<TraitChance>();
        foreach (var (id, info) in all)
        {
            var g = guaranteed.GetValueOrDefault(id);
            var chance = attempt[id] + g * (1 - attemptTotal);
            var origin = g > 0 && attempt[id] == 0
                ? guaranteedFrom[id]
                : q.TryGetValue(id, out var o) ? o.Origin : Origin.Both;
            var note = g > 0 ? "Via Skill Share+" : info.IsSkillShare ? "Skill Share is not passed by the normal attempt" : "";
            result.Add(new TraitChance(id, info.Name + (info.Level >= 2 ? "+" : ""), origin, chance, note));
        }

        var gTotal = guaranteed.Values.Sum();
        var any = 1 - (1 - gTotal) * Math.Max(0, 1 - attemptTotal);
        return (result.OrderByDescending(t => t.Chance).ThenBy(t => t.Name, StringComparer.Ordinal).ToList(), any);
    }

    /// <summary>Chance that one attempt picks each id: the parent is chosen first, then a uniform entry of its list.</summary>
    private static Dictionary<string, (double Chance, Origin Origin)> PickChances(List<string> fromA, List<string> fromB, double chooseA)
    {
        var r = new Dictionary<string, (double, Origin)>();
        foreach (var id in fromA.Distinct())
        {
            var c = chooseA * fromA.Count(x => x == id) / fromA.Count;
            r[id] = (c, Origin.ParentA);
        }

        foreach (var id in fromB.Distinct())
        {
            var c = (1 - chooseA) * fromB.Count(x => x == id) / fromB.Count;
            r[id] = r.TryGetValue(id, out var e) ? (e.Item1 + c, Origin.Both) : (c, Origin.ParentB);
        }

        return r;
    }

    // ---- Disorders ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Steps 5 and 6 by enumeration: each parent's roll (nothing, or one of its disorders), then, when fewer than two
    /// disorders were inherited, the inbreeding roll that draws one entry of the birth_defects pool. A drawn disorder
    /// the kitten already has adds nothing (ESTIMATED: the wiki does not say whether the game redraws).
    /// </summary>
    private static (List<TraitChance>, double, double) Disorders(ParentGenetics a, ParentGenetics b, BreedingConditions c)
    {
        static List<(string? Id, double P)> Rolls(ParentGenetics p)
        {
            if (p.Disorders.Count == 0)
            {
                return [(null, 1)];
            }

            var q = BreedingRules.ParentDisorderChance;
            return [(null, 1 - q), .. p.Disorders.GroupBy(d => d.Id).Select(g => ((string?)g.Key, q * g.Count() / p.Disorders.Count))];
        }

        var pI = BreedingRules.InbreedingDisorderChance(c.Inbreeding);
        var pool = c.InbreedingDisorderPool;
        var chance = new Dictionary<string, double>(StringComparer.Ordinal);
        double inbred = 0;
        foreach (var (x, px) in Rolls(a))
        {
            foreach (var (y, py) in Rolls(b))
            {
                var p = px * py;
                var held = new HashSet<string>(new[] { x, y }.OfType<string>(), StringComparer.Ordinal);
                foreach (var id in held)
                {
                    chance[id] = chance.GetValueOrDefault(id) + p;
                }

                if (held.Count >= BreedingRules.MaxDisorders)
                {
                    continue;
                }

                inbred += p * pI;
                if (pool is { Count: > 0 })
                {
                    foreach (var e in pool.Where(e => !held.Contains(e.Id)))
                    {
                        chance[e.Id] = chance.GetValueOrDefault(e.Id) + p * pI / pool.Count;
                    }
                }
            }
        }

        var names = a.Disorders.Concat(b.Disorders).Concat(pool ?? []).GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
        var list = chance.Where(kv => kv.Value > 0).Select(kv =>
        {
            var inA = a.Disorders.Any(d => d.Id == kv.Key);
            var inB = b.Disorders.Any(d => d.Id == kv.Key);
            var inPool = pool?.Any(d => d.Id == kv.Key) == true;
            var origin = inA && inB ? Origin.Both : inA ? Origin.ParentA : inB ? Origin.ParentB : Origin.Random;
            return new TraitChance(kv.Key, names[kv.Key], origin, kv.Value, inPool ? "Birth-defect pool (inbreeding)" : "");
        }).OrderByDescending(t => t.Chance).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();

        var pA = a.Disorders.Count > 0 ? BreedingRules.ParentDisorderChance : 0;
        var pB = b.Disorders.Count > 0 ? BreedingRules.ParentDisorderChance : 0;
        var any = 1 - (1 - pA) * (1 - pB) * (1 - pI);
        return (list, inbred, any);
    }

    // ---- Body parts --------------------------------------------------------------------------------------------

    /// <summary>Step 7 for one part: chance to take parent A's version.</summary>
    public static double TakeAChance(PartVersion a, PartVersion b, BreedingConditions c)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(c);
        if (a.SameAs(b))
        {
            return 1;
        }

        var s = c.Stimulation;
        var f = c.Inbreeding;
        return (a.Kind, b.Kind) switch
        {
            (PartKind.Mutation, PartKind.Ordinary) => BreedingRules.MutationOverOrdinary(s),
            (PartKind.Ordinary, PartKind.Mutation) => 1 - BreedingRules.MutationOverOrdinary(s),
            (PartKind.Ordinary, PartKind.BirthDefect) => BreedingRules.OrdinaryOverDefect(s, f),
            (PartKind.BirthDefect, PartKind.Ordinary) => 1 - BreedingRules.OrdinaryOverDefect(s, f),
            (PartKind.Mutation, PartKind.BirthDefect) => BreedingRules.MutationOverDefect(s, f),
            (PartKind.BirthDefect, PartKind.Mutation) => 1 - BreedingRules.MutationOverDefect(s, f),
            _ => 0.5,
        };
    }

    /// <summary>Chance that step 12 targets a given group.</summary>
    public static double DefectTargetChance(PartGroup group, double coi)
    {
        var pd = BreedingRules.NewBirthDefectChance(coi);
        if (coi <= BreedingRules.TwoDefectThreshold)
        {
            return pd / 10.0;
        }

        return ParentGenetics.IsPair(group) ? pd * 2.0 / 5.0 : 0;
    }

    private static List<PartPrediction> Parts(ParentGenetics a, ParentGenetics b, BreedingConditions c)
    {
        var result = new List<PartPrediction>();
        foreach (var group in Enum.GetValues<PartGroup>())
        {
            var pair = ParentGenetics.IsPair(group);
            var sides = pair ? new[] { PartSide.Left, PartSide.Right } : [PartSide.Whole];
            var mix = new List<(PartVersion V, Origin O, double P)>();
            var uncertain = false;
            foreach (var side in sides)
            {
                var va = a.Parts[(group, side)];
                var vb = b.Parts[(group, side)];
                var weight = pair ? BreedingRules.SymmetrizeLeftChance : 1.0;
                if (va.SameAs(vb))
                {
                    mix.Add((va, Origin.Both, weight));
                    continue;
                }

                uncertain |= va.Kind == PartKind.Unknown || vb.Kind == PartKind.Unknown;
                var pa = TakeAChance(va, vb, c);
                mix.Add((va, Origin.ParentA, weight * pa));
                mix.Add((vb, Origin.ParentB, weight * (1 - pa)));
            }

            var merged = new List<(PartVersion V, Origin O, double P)>();
            foreach (var m in mix.Where(m => m.P > 0))
            {
                var i = merged.FindIndex(x => x.V.SameAs(m.V));
                if (i < 0)
                {
                    merged.Add(m);
                }
                else
                {
                    merged[i] = (merged[i].V, merged[i].O == m.O ? m.O : Origin.Both, merged[i].P + m.P);
                }
            }

            var r = BreedingRules.RerollChance / BreedingRules.RerollChoices;
            var d = DefectTargetChance(group, c.Inbreeding);
            var replaceable = merged.Where(m => m.V.Kind != PartKind.BirthDefect).Sum(m => m.P);
            var outcomes = merged
                .Select(m => new PartOutcome(Key(m.V), m.V.Label, m.V.Kind, m.O,
                    m.P * (1 - r) * (m.V.Kind == PartKind.BirthDefect ? 1 : 1 - d)))
                .ToList();
            outcomes.Add(new PartOutcome(PartPrediction.RerollKey, "New random ordinary part (step 8)", PartKind.Ordinary, Origin.Random, r * (1 - d)));
            if (d > 0)
            {
                outcomes.Add(new PartOutcome(PartPrediction.NewDefectKey, "New birth defect (inbreeding)", PartKind.BirthDefect, Origin.Random,
                    d * (r + (1 - r) * replaceable)));
            }

            var note = pair ? "Left and right are made identical (step 9)." : "";
            result.Add(new PartPrediction(group, a.Parts[(group, sides[0])], b.Parts[(group, sides[0])],
                outcomes.OrderByDescending(o => o.Chance).ToList(), uncertain, note,
                merged.Where(m => m.V.Kind == PartKind.Mutation).Sum(m => m.P)));
        }

        return result;
    }

    /// <summary>
    /// Distribution of the number of part groups that end with a mutation. Groups are independent after step 9 except
    /// for the reroll (one of 11 choices, the result is ordinary) and the new birth defect (one group, or two pair
    /// groups above F 0.9), so every reroll/defect scenario is enumerated and the groups are convolved within it.
    /// At most 10 groups can carry a mutation, which is the game's mutation cap.
    /// </summary>
    public static IReadOnlyDictionary<int, double> MutatedGroups(IReadOnlyList<PartPrediction> parts, double coi)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var groups = parts.Select(p => p.Group).ToList();
        var m = parts.ToDictionary(p => p.Group, p => p.InheritedMutationChance);

        var r = BreedingRules.RerollChance;
        var rerolls = new List<(PartGroup? G, double P)> { (null, 1 - r + r * (BreedingRules.RerollChoices - groups.Count) / BreedingRules.RerollChoices) };
        rerolls.AddRange(groups.Select(g => ((PartGroup?)g, r / BreedingRules.RerollChoices)));

        var pd = BreedingRules.NewBirthDefectChance(coi);
        var defects = new List<(PartGroup[] Gs, double P)> { ([], 1 - pd) };
        if (pd > 0)
        {
            if (coi <= BreedingRules.TwoDefectThreshold)
            {
                defects.AddRange(groups.Select(g => (new[] { g }, pd / groups.Count)));
            }
            else
            {
                var pairs = groups.Where(ParentGenetics.IsPair).ToList();
                var combos = pairs.SelectMany((x, i) => pairs.Skip(i + 1).Select(y => new[] { x, y })).ToList();
                defects.AddRange(combos.Select(cmb => (cmb, pd / combos.Count)));
            }
        }

        var result = new Dictionary<int, double>();
        foreach (var (rg, rp) in rerolls)
        {
            foreach (var (dg, dp) in defects)
            {
                var weight = rp * dp;
                if (weight <= 0)
                {
                    continue;
                }

                var dist = new double[groups.Count + 1];
                dist[0] = 1;
                var used = 0;
                foreach (var g in groups)
                {
                    if (g == rg || dg.Contains(g))
                    {
                        continue;
                    }

                    var q = m[g];
                    for (var k = ++used; k >= 0; k--)
                    {
                        dist[k] = dist[k] * (1 - q) + (k > 0 ? dist[k - 1] * q : 0);
                    }
                }

                for (var k = 0; k < dist.Length; k++)
                {
                    if (dist[k] > 0)
                    {
                        Add(result, k, weight * dist[k]);
                    }
                }
            }
        }

        return result.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    /// <summary>Stable text key of a part version (table and index), used to group identical outcomes.</summary>
    public static string Key(PartVersion v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return $"{v.Table}:{v.Index}";
    }

    private static void Add(Dictionary<int, double> d, int k, double p) => d[k] = d.GetValueOrDefault(k) + p;
}
