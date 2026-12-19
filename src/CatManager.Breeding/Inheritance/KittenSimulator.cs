using CatManager.Core.Models;

namespace CatManager.Breeding.Inheritance;

/// <summary>Observed frequencies from a Monte Carlo run, keyed like <see cref="BreedingPrediction"/>.</summary>
public sealed record SimulationResult(
    long Samples,
    int Seed,
    IReadOnlyList<IReadOnlyDictionary<int, double>> StatValues,
    IReadOnlyDictionary<int, double> TotalBaseStats,
    double AnyActive,
    IReadOnlyDictionary<string, double> Actives,
    double AnyPassive,
    IReadOnlyDictionary<string, double> Passives,
    IReadOnlyDictionary<string, double> Disorders,
    double InbreedingDisorder,
    double AnyDisorder,
    IReadOnlyDictionary<PartGroup, IReadOnlyDictionary<string, double>> Parts,
    IReadOnlyDictionary<int, double> MutatedGroups,
    bool Cancelled);

/// <summary>
/// Draws whole kittens step by step with the rules in <see cref="BreedingRules"/>, in the order of the Breeding wiki
/// (stats; Skill Share+; actives; passive; disorders; inbreeding disorder; parts; reroll; symmetry; birth defect).
/// It shares no probability arithmetic with <see cref="InheritanceCalculator"/>, so agreement is a real check.
/// </summary>
public static class KittenSimulator
{
    /// <summary>Draws <paramref name="samples"/> kittens in parallel (one seeded random stream per worker, so a run is reproducible) and tallies every outcome. Cancellation returns the tally so far, marked as cancelled.</summary>
    public static SimulationResult Run(ParentGenetics a, ParentGenetics b, BreedingConditions c, long samples, int seed,
        IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentOutOfRangeException.ThrowIfLessThan(samples, 1);

        var workers = Math.Max(1, Math.Min(Environment.ProcessorCount, (int)Math.Min(samples / 5000 + 1, 64)));
        var tallies = new Tally[workers];
        long done = 0;
        var cancelled = false;
        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, w =>
        {
            var rng = new Random(HashCode.Combine(seed, w));
            var t = tallies[w] = new Tally();
            var n = samples / workers + (w < samples % workers ? 1 : 0);
            for (long i = 0; i < n; i++)
            {
                if ((i & 4095) == 0)
                {
                    if (cancellation.IsCancellationRequested)
                    {
                        cancelled = true;
                        return;
                    }

                    var total = Interlocked.Add(ref done, i == 0 ? 0 : 4096);
                    progress?.Report(Math.Min(1, (double)total / samples));
                }

                t.Add(Draw(a, b, c, rng));
            }
        });

        var all = new Tally();
        foreach (var t in tallies)
        {
            if (t is not null)
            {
                all.Merge(t);
            }
        }

        progress?.Report(1);
        return all.ToResult(seed, cancelled);
    }

    /// <summary>One kitten. Public for tests.</summary>
    public static Kitten Draw(ParentGenetics a, ParentGenetics b, BreedingConditions c, Random rng)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(rng);
        var s = c.Stimulation;

        // Step 1: stats.
        var stats = new int[StatBlock.Count];
        var high = BreedingRules.HigherStatChance(s);
        for (var i = 0; i < stats.Length; i++)
        {
            var x = a.BaseStats[(StatKind)i];
            var y = b.BaseStats[(StatKind)i];
            stats[i] = x == y ? x : rng.NextDouble() < high ? Math.Max(x, y) : Math.Min(x, y);
        }

        // Step 2: Skill Share+.
        var passives = new HashSet<string>(StringComparer.Ordinal);
        string? sharedPassive = null;
        if (BreedingRules.SkillSharePlus(a, b) is { Pool.Count: > 0 } plus)
        {
            sharedPassive = plus.Pool[rng.Next(plus.Pool.Count)].Id;
            passives.Add(sharedPassive);
        }

        // Step 3: two active attempts.
        var actives = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chance in new[] { BreedingRules.FirstActiveChance(s), BreedingRules.SecondActiveChance(s) })
        {
            if (rng.NextDouble() < chance)
            {
                var parent = PickParent(a, b, s, a.HasClassActives, b.HasClassActives, rng);
                if (parent.Actives.Count > 0)
                {
                    actives.Add(parent.Actives[rng.Next(parent.Actives.Count)].Id);
                }
            }
        }

        // Step 4: one passive attempt; Skill Share or the step-2 passive is skipped, not rerolled.
        // A passive that is not skipped replaces the step-2 passive (game bug listed on the wiki).
        if (rng.NextDouble() < BreedingRules.PassiveChance(s))
        {
            var parent = PickParent(a, b, s, a.HasClassPassives, b.HasClassPassives, rng);
            if (parent.Passives.Count > 0)
            {
                var p = parent.Passives[rng.Next(parent.Passives.Count)];
                if (!p.IsSkillShare && !string.Equals(p.Id, sharedPassive, StringComparison.Ordinal))
                {
                    passives.Clear();
                    passives.Add(p.Id);
                }
            }
        }

        // Step 5: disorders from each parent; step 6: inbreeding disorder if fewer than two.
        var disorders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parent in new[] { a, b })
        {
            if (parent.Disorders.Count > 0 && rng.NextDouble() < BreedingRules.ParentDisorderChance)
            {
                disorders.Add(parent.Disorders[rng.Next(parent.Disorders.Count)].Id);
            }
        }

        var inbredDisorder = disorders.Count < BreedingRules.MaxDisorders && rng.NextDouble() < BreedingRules.InbreedingDisorderChance(c.Inbreeding);
        if (inbredDisorder && c.InbreedingDisorderPool is { Count: > 0 } pool)
        {
            disorders.Add(pool[rng.Next(pool.Count)].Id);
        }

        // Step 7: each of the 15 parts on its own.
        var sides = new Dictionary<(PartGroup, PartSide), string>();
        var kinds = new Dictionary<string, PartKind>(StringComparer.Ordinal);
        foreach (var key in ParentGenetics.AllParts)
        {
            var va = a.Parts[key];
            var vb = b.Parts[key];
            var v = rng.NextDouble() < InheritanceCalculator.TakeAChance(va, vb, c) ? va : vb;
            var k = InheritanceCalculator.Key(v);
            sides[key] = k;
            kinds[k] = v.Kind;
        }

        // Step 8: maybe reroll one of 11 choices (10 groups or the fur palette).
        var groups = Enum.GetValues<PartGroup>();
        var final = new Dictionary<PartGroup, string>();
        PartGroup? rerolled = null;
        if (rng.NextDouble() < BreedingRules.RerollChance)
        {
            var pick = rng.Next(BreedingRules.RerollChoices);
            if (pick < groups.Length)
            {
                rerolled = groups[pick];
            }
        }

        // Step 9: make pairs symmetric.
        foreach (var g in groups)
        {
            final[g] = ParentGenetics.IsPair(g)
                ? rng.NextDouble() < BreedingRules.SymmetrizeLeftChance ? sides[(g, PartSide.Left)] : sides[(g, PartSide.Right)]
                : sides[(g, PartSide.Whole)];
        }

        if (rerolled is { } rg)
        {
            final[rg] = PartPrediction.RerollKey;
        }

        // Step 12: birth defect from inbreeding; never replaces a defect.
        if (rng.NextDouble() < BreedingRules.NewBirthDefectChance(c.Inbreeding))
        {
            IEnumerable<PartGroup> targets;
            if (c.Inbreeding <= BreedingRules.TwoDefectThreshold)
            {
                targets = [groups[rng.Next(groups.Length)]];
            }
            else
            {
                var pairs = groups.Where(ParentGenetics.IsPair).ToList();
                var first = rng.Next(pairs.Count);
                var second = rng.Next(pairs.Count - 1);
                if (second >= first)
                {
                    second++;
                }

                targets = [pairs[first], pairs[second]];
            }

            foreach (var g in targets)
            {
                var cur = final[g];
                if (cur == PartPrediction.RerollKey || !kinds.TryGetValue(cur, out var kind) || kind != PartKind.BirthDefect)
                {
                    final[g] = PartPrediction.NewDefectKey;
                }
            }
        }

        var mutated = final.Values.Count(k => kinds.TryGetValue(k, out var kind) && kind == PartKind.Mutation);
        return new Kitten(stats, actives, passives, disorders, inbredDisorder, final, mutated);
    }

    private static ParentGenetics PickParent(ParentGenetics a, ParentGenetics b, int s, bool aClass, bool bClass, Random rng)
    {
        if (aClass != bClass && rng.NextDouble() < BreedingRules.ForceClassParentChance(s))
        {
            return aClass ? a : b;
        }

        return rng.NextDouble() < 0.5 ? a : b;
    }

    public sealed record Kitten(
        int[] Stats,
        IReadOnlySet<string> Actives,
        IReadOnlySet<string> Passives,
        IReadOnlySet<string> Disorders,
        bool InbreedingDisorder,
        IReadOnlyDictionary<PartGroup, string> Parts,
        int MutatedGroups);

    private sealed class Tally
    {
        private long _n;
        private long _anyActive;
        private long _anyPassive;
        private long _inbred;
        private long _anyDisorder;
        private readonly Dictionary<int, long>[] _stats = Enumerable.Range(0, StatBlock.Count).Select(_ => new Dictionary<int, long>()).ToArray();
        private readonly Dictionary<int, long> _total = [];
        private readonly Dictionary<int, long> _mutated = [];
        private readonly Dictionary<string, long> _actives = new(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _passives = new(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _disorders = new(StringComparer.Ordinal);
        private readonly Dictionary<PartGroup, Dictionary<string, long>> _parts = Enum.GetValues<PartGroup>().ToDictionary(g => g, _ => new Dictionary<string, long>(StringComparer.Ordinal));

        /// <summary>Counts one simulated kitten.</summary>
        public void Add(Kitten k)
        {
            _n++;
            for (var i = 0; i < k.Stats.Length; i++)
            {
                Inc(_stats[i], k.Stats[i]);
            }

            Inc(_total, k.Stats.Sum());
            Inc(_mutated, k.MutatedGroups);
            _anyActive += k.Actives.Count > 0 ? 1 : 0;
            _anyPassive += k.Passives.Count > 0 ? 1 : 0;
            _inbred += k.InbreedingDisorder ? 1 : 0;
            _anyDisorder += k.Disorders.Count > 0 || k.InbreedingDisorder ? 1 : 0;
            foreach (var x in k.Actives)
            {
                Inc(_actives, x);
            }

            foreach (var x in k.Passives)
            {
                Inc(_passives, x);
            }

            foreach (var x in k.Disorders)
            {
                Inc(_disorders, x);
            }

            foreach (var (g, key) in k.Parts)
            {
                Inc(_parts[g], key);
            }
        }

        /// <summary>Adds another worker's counts to this one.</summary>
        public void Merge(Tally o)
        {
            _n += o._n;
            _anyActive += o._anyActive;
            _anyPassive += o._anyPassive;
            _inbred += o._inbred;
            _anyDisorder += o._anyDisorder;
            for (var i = 0; i < _stats.Length; i++)
            {
                MergeInto(_stats[i], o._stats[i]);
            }

            MergeInto(_total, o._total);
            MergeInto(_mutated, o._mutated);
            MergeInto(_actives, o._actives);
            MergeInto(_passives, o._passives);
            MergeInto(_disorders, o._disorders);
            foreach (var g in _parts.Keys)
            {
                MergeInto(_parts[g], o._parts[g]);
            }
        }

        /// <summary>Turns the counts into relative frequencies.</summary>
        public SimulationResult ToResult(int seed, bool cancelled)
        {
            double n = Math.Max(1, _n);
            IReadOnlyDictionary<TK, double> F<TK>(Dictionary<TK, long> d) where TK : notnull => d.ToDictionary(kv => kv.Key, kv => kv.Value / n);
            return new SimulationResult(_n, seed, _stats.Select(F).ToList(), F(_total), _anyActive / n, F(_actives), _anyPassive / n,
                F(_passives), F(_disorders), _inbred / n, _anyDisorder / n, _parts.ToDictionary(kv => kv.Key, kv => F(kv.Value)), F(_mutated), cancelled);
        }

        private static void Inc<TK>(Dictionary<TK, long> d, TK k) where TK : notnull => d[k] = d.GetValueOrDefault(k) + 1;

        private static void MergeInto<TK>(Dictionary<TK, long> into, Dictionary<TK, long> from) where TK : notnull
        {
            foreach (var (k, v) in from)
            {
                into[k] = into.GetValueOrDefault(k) + v;
            }
        }
    }
}
