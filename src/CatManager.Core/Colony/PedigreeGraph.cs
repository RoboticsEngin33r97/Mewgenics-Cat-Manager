using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Core.Colony;

/// <summary>
/// Parent/child graph built only from the save's recorded parentage (files/pedigree).
/// Includes ancestors that no longer have a cat record. Nothing is inferred from names or birthdays.
/// </summary>
public sealed class PedigreeGraph
{
    private readonly Dictionary<CatId, (CatId? A, CatId? B)> _parents = [];
    private readonly Dictionary<CatId, List<CatId>> _children = [];
    private readonly Dictionary<CatId, int> _generation = [];
    private readonly HashSet<CatId> _unknownParentage = [];

    /// <summary>Builds the parent and child links of every cat in <paramref name="cats"/> from the pedigree map. Parentage is never inferred from names or generations.</summary>
    public PedigreeGraph(PedigreeData? pedigree, IEnumerable<CatId> cats)
    {
        ArgumentNullException.ThrowIfNull(cats);
        foreach (var e in pedigree?.Entries.Values ?? [])
        {
            _parents[e.Child] = (e.ParentA, e.ParentB);
            foreach (var p in new[] { e.ParentA, e.ParentB })
            {
                if (p is { } parent)
                {
                    if (!_children.TryGetValue(parent, out var list))
                    {
                        _children[parent] = list = [];
                    }

                    list.Add(e.Child);
                }
            }
        }

        foreach (var id in cats.Where(id => !_parents.ContainsKey(id)))
        {
            _unknownParentage.Add(id);
        }
    }

    /// <summary>Every id that appears in the pedigree or as a cat.</summary>
    public IEnumerable<CatId> Ids => _parents.Keys.Union(_unknownParentage).Union(_children.Keys);

    /// <summary>Recorded parents. Empty for founders and for cats without a pedigree entry (check <see cref="HasPedigree"/>).</summary>
    public IReadOnlyList<CatId> ParentsOf(CatId id)
    {
        if (!_parents.TryGetValue(id, out var p))
        {
            return [];
        }

        var list = new List<CatId>(2);
        if (p.A is { } a)
        {
            list.Add(a);
        }

        if (p.B is { } b && b != p.A)
        {
            list.Add(b);
        }

        return list;
    }

    /// <summary>The cat's two recorded parents; null for an unknown parent.</summary>
    public (CatId? A, CatId? B) ParentPair(CatId id) => _parents.TryGetValue(id, out var p) ? p : (null, null);

    /// <summary>False when the cat has no pedigree entry at all, so its parentage is unknown (not "founder").</summary>
    public bool HasPedigree(CatId id) => _parents.ContainsKey(id);

    /// <summary>True when the cat is recorded with both parents unknown.</summary>
    public bool IsFounder(CatId id) => _parents.TryGetValue(id, out var p) && p.A is null && p.B is null;

    /// <summary>The cat's recorded children.</summary>
    public IReadOnlyList<CatId> ChildrenOf(CatId id) => _children.TryGetValue(id, out var c) ? c : [];

    /// <summary>
    /// Generation from recorded parentage: founders are 0, a kitten is 1 + the higher parent generation.
    /// Null when the cat's own parentage is unknown.
    /// </summary>
    public int? GenerationOf(CatId id)
    {
        if (!_parents.ContainsKey(id))
        {
            return null;
        }

        if (_generation.TryGetValue(id, out var g))
        {
            return g;
        }

        // Iterative to stay safe on deep lines; cycles (corrupt data) are cut by the visiting set.
        var stack = new Stack<(CatId Id, bool Expanded)>();
        var visiting = new HashSet<CatId>();
        stack.Push((id, false));
        while (stack.Count > 0)
        {
            var (cur, expanded) = stack.Pop();
            if (_generation.ContainsKey(cur))
            {
                continue;
            }

            var parents = ParentsOf(cur).Where(_parents.ContainsKey).ToList();
            if (!expanded)
            {
                visiting.Add(cur);
                stack.Push((cur, true));
                foreach (var p in parents.Where(p => !_generation.ContainsKey(p) && !visiting.Contains(p)))
                {
                    stack.Push((p, false));
                }
            }
            else
            {
                _generation[cur] = parents.Count == 0 ? 0 : 1 + parents.Max(p => _generation.GetValueOrDefault(p));
                visiting.Remove(cur);
            }
        }

        return _generation[id];
    }

    /// <summary>Every recorded ancestor of the cat (each once).</summary>
    public IReadOnlySet<CatId> AncestorsOf(CatId id) => Walk(id, ParentsOf);

    /// <summary>Every recorded descendant of the cat (each once).</summary>
    public IReadOnlySet<CatId> DescendantsOf(CatId id) => Walk(id, ChildrenOf);

    /// <summary>Cats sharing at least one recorded parent.</summary>
    public IReadOnlySet<CatId> SiblingsOf(CatId id)
    {
        var set = new HashSet<CatId>();
        foreach (var p in ParentsOf(id))
        {
            set.UnionWith(ChildrenOf(p));
        }

        set.Remove(id);
        return set;
    }

    /// <summary>
    /// Longest recorded line of ancestry above the cat, in generations (0 for founders, null if its parentage is unknown).
    /// Ancestors without their own pedigree entry count as one generation.
    /// </summary>
    public int? PedigreeDepth(CatId id) => _parents.ContainsKey(id) ? Depth(id, []) : null;

    private readonly Dictionary<CatId, int> _depth = [];

    private int Depth(CatId id, HashSet<CatId> visiting)
    {
        if (_depth.TryGetValue(id, out var d))
        {
            return d;
        }

        if (!visiting.Add(id))
        {
            return 0; // cycle in corrupt data
        }

        var parents = ParentsOf(id);
        d = parents.Count == 0 ? 0 : 1 + parents.Max(p => Depth(p, visiting));
        visiting.Remove(id);
        _depth[id] = d;
        return d;
    }

    private static HashSet<CatId> Walk(CatId start, Func<CatId, IReadOnlyList<CatId>> next)
    {
        var seen = new HashSet<CatId>();
        var stack = new Stack<CatId>(next(start));
        while (stack.Count > 0)
        {
            var c = stack.Pop();
            if (c != start && seen.Add(c))
            {
                foreach (var n in next(c))
                {
                    stack.Push(n);
                }
            }
        }

        return seen;
    }
}
