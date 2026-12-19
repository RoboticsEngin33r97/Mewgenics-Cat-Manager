using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Breeding.Genetics;

/// <summary>
/// Wright's coefficient of inbreeding through the coefficient of kinship φ, computed the way the game does
/// (port of <c>score_coefficient_of_inbreeding</c> as reverse-engineered by polymeric, mewgenics_analysis, MIT):
/// <list type="bullet">
/// <item>COI(kitten) = φ(parent A, parent B).</item>
/// <item>φ(y, y) = ½ (1 + COI(y)).</item>
/// <item>φ(x, y) = ½ (φ(x, A(y)) + φ(x, B(y))) with x &lt; y by id, so the younger cat (higher id) is expanded.</item>
/// <item>φ is 0 when either cat is absent (founder parent written as -1) (checked before φ(y, y), so φ(-1, -1) = 0) or has no pedigree entry.</item>
/// </list>
/// Every COI is recomputed here from parentage only; the values the game stored are never used in the calculation,
/// so they can be compared with the result (<see cref="Validate"/>).
/// </summary>
public sealed class KinshipCalculator
{
    private readonly Dictionary<CatId, (CatId? A, CatId? B)> _parents = [];
    private readonly Dictionary<CatId, double> _coi = [];
    private readonly Dictionary<(long, long), double> _phi = [];
    private readonly List<string> _issues = [];
    private readonly Lock _lock = new();

    /// <summary>Builds the calculator from the save's pedigree map and computes the COI of every recorded cat at once, parents before kittens (see BREEDING_FORMULAS.md §1–§2). A null pedigree gives an empty calculator.</summary>
    public KinshipCalculator(PedigreeData? pedigree)
    {
        Pedigree = pedigree;
        foreach (var e in pedigree?.Entries.Values ?? [])
        {
            _parents[e.Child] = (e.ParentA, e.ParentB);
        }

        foreach (var id in TopologicalOrder())
        {
            var (a, b) = _parents[id];
            _coi[id] = PhiCore(a, b);
        }
    }

    public PedigreeData? Pedigree { get; }

    /// <summary>Problems found in the pedigree (cycles). Empty for a consistent save.</summary>
    public IReadOnlyList<string> Issues => _issues;

    /// <summary>True when the cat has its own entry in the pedigree map (its parents are recorded, possibly as unknown).</summary>
    public bool HasEntry(CatId id) => _parents.ContainsKey(id);

    /// <summary>The cat's recorded parents; null for an unknown parent or a cat without a pedigree entry.</summary>
    public (CatId? A, CatId? B) ParentsOf(CatId id) => _parents.TryGetValue(id, out var p) ? p : (null, null);

    /// <summary>Recomputed COI of a cat; null when it has no pedigree entry (then its inbreeding is unknown, not zero).</summary>
    public double? InbreedingOf(CatId id) => _coi.TryGetValue(id, out var f) ? f : null;

    /// <summary>Coefficient of kinship φ(a, b): the chance that a gene drawn from each is identical by descent.</summary>
    public double Kinship(CatId a, CatId b)
    {
        lock (_lock)
        {
            return PhiCore(a, b);
        }
    }

    /// <summary>COI a kitten of <paramref name="a"/> and <paramref name="b"/> would get (= φ(a, b)).</summary>
    public double OffspringInbreeding(CatId a, CatId b) => Kinship(a, b);

    /// <summary>
    /// Wright's coefficient of relationship r = 2φ / √((1 + F_a)(1 + F_b)); 0.5 for parent/child or full siblings
    /// of unrelated, non-inbred parents. Null when either cat's own inbreeding is unknown.
    /// </summary>
    public double? Relatedness(CatId a, CatId b)
    {
        if (InbreedingOf(a) is not { } fa || InbreedingOf(b) is not { } fb)
        {
            return null;
        }

        return a == b ? 1.0 : 2 * Kinship(a, b) / Math.Sqrt((1 + fa) * (1 + fb));
    }

    /// <summary>Compares the recomputed values with what the game stored in the pedigree and its pair memo.</summary>
    public KinshipValidation Validate(IEnumerable<CatRecord>? cats = null, double tolerance = 1e-9)
    {
        var mismatches = new List<KinshipMismatch>();
        int entries = 0, pairs = 0, records = 0;
        foreach (var e in Pedigree?.Entries.Values ?? [])
        {
            entries++;
            var ours = _coi[e.Child];
            if (Math.Abs(ours - e.CoefficientOfInbreeding) > tolerance)
            {
                mismatches.Add(new KinshipMismatch(KinshipSource.PedigreeEntry, e.Child, null, e.CoefficientOfInbreeding, ours));
            }
        }

        foreach (var m in Pedigree?.PairMemo ?? [])
        {
            pairs++;
            var ours = Kinship(m.ParentA, m.ParentB);
            if (Math.Abs(ours - m.CoefficientOfInbreeding) > tolerance)
            {
                mismatches.Add(new KinshipMismatch(KinshipSource.PairMemo, m.ParentA, m.ParentB, m.CoefficientOfInbreeding, ours));
            }
        }

        foreach (var c in cats ?? [])
        {
            if (InbreedingOf(c.Id) is not { } ours)
            {
                continue;
            }

            records++;
            if (Math.Abs(ours - c.CoefficientOfInbreeding) > tolerance)
            {
                mismatches.Add(new KinshipMismatch(KinshipSource.CatRecord, c.Id, null, c.CoefficientOfInbreeding, ours));
            }
        }

        return new KinshipValidation(entries, pairs, records, mismatches);
    }

    /// <summary>Parents before children (Kahn). Cats on a cycle (corrupt data) are reported and get no COI.</summary>
    private List<CatId> TopologicalOrder()
    {
        var pending = new Dictionary<CatId, int>();
        var children = new Dictionary<CatId, List<CatId>>();
        foreach (var (child, (a, b)) in _parents)
        {
            var n = 0;
            foreach (var p in Distinct(a, b))
            {
                if (_parents.ContainsKey(p))
                {
                    n++;
                    if (!children.TryGetValue(p, out var list))
                    {
                        children[p] = list = [];
                    }

                    list.Add(child);
                }
            }

            pending[child] = n;
        }

        var queue = new Queue<CatId>(pending.Where(kv => kv.Value == 0).Select(kv => kv.Key).Order());
        var order = new List<CatId>(_parents.Count);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            order.Add(id);
            foreach (var c in children.GetValueOrDefault(id) ?? [])
            {
                if (--pending[c] == 0)
                {
                    queue.Enqueue(c);
                }
            }
        }

        if (order.Count < _parents.Count)
        {
            var stuck = _parents.Keys.Except(order).Order().ToList();
            _issues.Add($"Pedigree has a cycle through {stuck.Count} cat(s) ({string.Join(", ", stuck.Take(10))}); their inbreeding is not computed.");
            foreach (var s in stuck)
            {
                _parents.Remove(s);
            }
        }

        return order;
    }

    private static IEnumerable<CatId> Distinct(CatId? a, CatId? b)
    {
        if (a is { } x)
        {
            yield return x;
        }

        if (b is { } y && y != a)
        {
            yield return y;
        }
    }

    private static (long, long) Key(long x, long y) => x <= y ? (x, y) : (y, x);

    /// <summary>Iterative φ with memo, mirroring the game's work stack. Not thread-safe; callers lock.</summary>
    private double PhiCore(CatId? first, CatId? second)
    {
        if (first is not { } a || second is not { } b || a.Value < 0 || b.Value < 0)
        {
            return 0.0;
        }

        var root = Key(a.Value, b.Value);
        var stack = new Stack<(long X, long Y)>();
        var expanding = new HashSet<(long, long)>(); // the chain of pairs waiting for their parts
        stack.Push(root);
        while (stack.Count > 0)
        {
            var pair = stack.Peek();
            if (_phi.ContainsKey(pair))
            {
                stack.Pop();
                continue;
            }

            var (x, y) = pair;
            var cx = new CatId(x);
            var cy = new CatId(y);
            if (x == y)
            {
                // A cat without a pedigree entry counts as not inbred here, as in the game.
                _phi[pair] = 0.5 * (1.0 + _coi.GetValueOrDefault(cy));
                continue;
            }

            if (!_parents.TryGetValue(cx, out _) || !_parents.TryGetValue(cy, out var py))
            {
                _phi[pair] = 0.0;
                continue;
            }

            var ka = py.A is { } pa ? Key(x, pa.Value) : ((long, long)?)null;
            var kb = py.B is { } pb ? Key(x, pb.Value) : ((long, long)?)null;
            var waiting = false;
            foreach (var k in new[] { ka, kb })
            {
                // A part already on the chain would mean a cycle; it then counts as 0. This cannot happen once
                // cycles are removed, because every step replaces one cat by its parent.
                if (k is { } dep && !_phi.ContainsKey(dep) && !expanding.Contains(dep))
                {
                    stack.Push(dep);
                    waiting = true;
                }
            }

            if (waiting)
            {
                expanding.Add(pair);
                continue;
            }

            var va = ka is { } a2 ? _phi.GetValueOrDefault(a2) : 0.0;
            var vb = kb is { } b2 ? _phi.GetValueOrDefault(b2) : 0.0;
            _phi[pair] = 0.5 * (va + vb);
            expanding.Remove(pair);
        }

        return _phi[root];
    }
}

public enum KinshipSource
{
    PedigreeEntry,
    PairMemo,
    CatRecord,
}

/// <param name="Other">Second parent for <see cref="KinshipSource.PairMemo"/>; null otherwise.</param>
public sealed record KinshipMismatch(KinshipSource Source, CatId Cat, CatId? Other, double Game, double Ours);

/// <summary>Outcome of comparing our COI with the game's stored values.</summary>
public sealed record KinshipValidation(int PedigreeEntries, int PairMemos, int CatRecords, IReadOnlyList<KinshipMismatch> Mismatches)
{
    public int Compared => PedigreeEntries + PairMemos + CatRecords;
    public bool AllMatch => Mismatches.Count == 0;
}
