using CatManager.Core.Models;

namespace CatManager.Core.Colony;

public enum TreeNodeRole
{
    Focus,
    Ancestor,
    Descendant,
    Sibling,
    Member,
}

/// <summary>A placed card. Coordinates are the card's top-left corner.</summary>
/// <param name="Key">Unique per card; a cat can have several cards in an individual tree (repeated ancestors).</param>
/// <param name="Level">Generations from the focus: negative above (ancestors), positive below; the colony generation in the colony view.</param>
/// <param name="CanToggle">The card has parents (ancestor side) or children (descendant side) that can be shown or hidden.</param>
/// <param name="IsOpen">Those parents or children are currently shown.</param>
/// <param name="IsRepeat">The cat appears on more than one card: it is reached by more than one line (a sign of inbreeding).</param>
public sealed record LayoutNode(int Key, CatId Cat, double X, double Y, TreeNodeRole Role, int Level, bool CanToggle, bool IsOpen, bool IsRepeat);

public sealed record LayoutEdge(int ParentKey, int ChildKey);

public sealed record GenealogyLayout(IReadOnlyList<LayoutNode> Nodes, IReadOnlyList<LayoutEdge> Edges, double Width, double Height)
{
    public static GenealogyLayout Empty { get; } = new([], [], 0, 0);
}

public sealed record TreeLayoutOptions
{
    public int AncestorGenerations { get; init; } = 3;
    public int DescendantGenerations { get; init; } = 2;
    public bool ShowSiblings { get; init; } = true;

    /// <summary>Cats whose parents are shown although beyond the depth, or hidden although within it.</summary>
    public IReadOnlySet<CatId> ToggledAncestors { get; init; } = new HashSet<CatId>();

    /// <summary>Same for the children of cats on the descendant side.</summary>
    public IReadOnlySet<CatId> ToggledDescendants { get; init; } = new HashSet<CatId>();

    public double NodeWidth { get; init; } = 176;
    public double NodeHeight { get; init; } = 64;
    public double HorizontalGap { get; init; } = 14;
    public double VerticalGap { get; init; } = 56;
    public double Margin { get; init; } = 24;
}

/// <summary>Positions cards for the individual tree and the colony genealogy, from recorded parentage only.</summary>
public static class GenealogyLayouts
{
    private const int MaxLevels = 40;

    private sealed class TreeNode(CatId cat, int depth)
    {
        public CatId Cat { get; } = cat;
        public int Depth { get; } = depth;
        public List<TreeNode> Next { get; } = [];
        public bool CanToggle { get; set; }
        public bool IsOpen { get; set; }
        public double X { get; set; }
        public int Key { get; set; }
    }

    /// <summary>Ancestors above, descendants below, siblings beside the focus cat.</summary>
    public static GenealogyLayout Individual(PedigreeGraph graph, CatId focus, TreeLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(options);
        var step = options.NodeWidth + options.HorizontalGap;
        var rowStep = options.NodeHeight + options.VerticalGap;

        var up = Build(focus, 0, graph.ParentsOf, options.AncestorGenerations, options.ToggledAncestors, [focus]);
        var down = Build(focus, 0, graph.ChildrenOf, options.DescendantGenerations, options.ToggledDescendants, [focus]);
        var leaf = 0.0;
        Place(up, ref leaf, step);
        leaf = 0.0;
        Place(down, ref leaf, step);
        var shift = up.X - down.X;

        var nodes = new List<LayoutNode>();
        var edges = new List<LayoutEdge>();
        var counts = new Dictionary<CatId, int>();
        Count(up, counts, skipRoot: false);
        Count(down, counts, skipRoot: true);
        var key = 0;

        // The focus card carries the toggle state of both sides; the up tree owns it.
        up.Key = key++;
        down.Key = up.Key;
        nodes.Add(new LayoutNode(up.Key, focus, up.X, 0, TreeNodeRole.Focus, 0,
            up.CanToggle || down.CanToggle, up.IsOpen || down.IsOpen, false));
        Emit(up, -1, TreeNodeRole.Ancestor, 0);
        Emit(down, +1, TreeNodeRole.Descendant, shift);

        if (options.ShowSiblings)
        {
            var parentCards = up.Next.ToDictionary(n => n.Cat, n => n.Key);
            var i = 0;
            foreach (var sib in graph.SiblingsOf(focus).Order())
            {
                // Alternate right and left of the focus card on its row (the row holds nothing else).
                var offset = (i / 2 + 1) * step * (i % 2 == 0 ? 1 : -1);
                var k = key++;
                nodes.Add(new LayoutNode(k, sib, up.X + offset, 0, TreeNodeRole.Sibling, 0, false, false, false));
                foreach (var p in graph.ParentsOf(sib))
                {
                    if (parentCards.TryGetValue(p, out var pk))
                    {
                        edges.Add(new LayoutEdge(pk, k));
                    }
                }

                i++;
            }
        }

        return Normalize(nodes, edges, options);

        void Emit(TreeNode node, int direction, TreeNodeRole role, double dx)
        {
            foreach (var n in node.Next)
            {
                n.Key = key++;
                nodes.Add(new LayoutNode(n.Key, n.Cat, n.X + dx, direction * n.Depth * rowStep, role, direction * n.Depth,
                    n.CanToggle, n.IsOpen, counts.GetValueOrDefault(n.Cat) > 1));
                edges.Add(direction < 0 ? new LayoutEdge(n.Key, node.Key) : new LayoutEdge(node.Key, n.Key));
                Emit(n, direction, role, dx);
            }
        }
    }

    private static TreeNode Build(CatId cat, int depth, Func<CatId, IReadOnlyList<CatId>> next, int defaultDepth,
        IReadOnlySet<CatId> toggled, HashSet<CatId> placed)
    {
        var node = new TreeNode(cat, depth);
        var items = next(cat);
        // A cat already drawn elsewhere on this side is not expanded again: its line is shown once.
        var repeat = depth > 0 && !placed.Add(cat);
        node.CanToggle = items.Count > 0 && !repeat && depth < MaxLevels;
        node.IsOpen = node.CanToggle && ((depth < defaultDepth) ^ toggled.Contains(cat));
        if (node.IsOpen)
        {
            foreach (var n in items.OrderBy(i => i))
            {
                node.Next.Add(Build(n, depth + 1, next, defaultDepth, toggled, placed));
            }
        }

        return node;
    }

    private static void Place(TreeNode node, ref double nextLeaf, double step)
    {
        if (node.Next.Count == 0)
        {
            node.X = nextLeaf;
            nextLeaf += step;
            return;
        }

        foreach (var n in node.Next)
        {
            Place(n, ref nextLeaf, step);
        }

        node.X = (node.Next[0].X + node.Next[^1].X) / 2;
    }

    private static void Count(TreeNode node, Dictionary<CatId, int> counts, bool skipRoot)
    {
        if (!skipRoot)
        {
            counts[node.Cat] = counts.GetValueOrDefault(node.Cat) + 1;
        }

        foreach (var n in node.Next)
        {
            Count(n, counts, false);
        }
    }

    /// <summary>
    /// Every cat in rows by generation, ordered to keep parents above their kittens (barycentre sweeps).
    /// Each family (connected by recorded parentage) is laid out on its own and the families are packed in shelves,
    /// largest first; cats with no recorded family at all form a grid at the end. Ancestors that no longer have a
    /// cat record are included.
    /// </summary>
    public static GenealogyLayout Colony(PedigreeGraph graph, IEnumerable<CatId> cats, TreeLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(options);
        var ids = cats.Union(graph.Ids).Distinct().ToList();
        if (ids.Count == 0)
        {
            return GenealogyLayout.Empty;
        }

        var step = options.NodeWidth + options.HorizontalGap;
        var rowStep = options.NodeHeight + options.VerticalGap;
        var isolated = ids.Where(i => graph.ParentsOf(i).Count == 0 && graph.ChildrenOf(i).Count == 0).Order().ToList();
        var isolatedSet = isolated.ToHashSet();
        var families = Components(graph, ids.Where(i => !isolatedSet.Contains(i)).ToList())
            .Select(c => LayoutFamily(graph, c, step))
            .OrderByDescending(f => f.Width)
            .ThenBy(f => f.Positions.Keys.Min())
            .ToList();

        // Shelf width: the widest family, but at least what keeps the whole picture roughly 16:9.
        var area = families.Sum(f => f.Width * (f.Levels * rowStep)) + isolated.Count * step * rowStep;
        var shelfWidth = Math.Max(families.Count == 0 ? 0 : families.Max(f => f.Width), Math.Sqrt(area * 16 / 9));

        var nodes = new List<LayoutNode>();
        double shelfX = 0, shelfY = 0, shelfHeight = 0;
        foreach (var fam in families)
        {
            if (shelfX > 0 && shelfX + fam.Width > shelfWidth)
            {
                shelfX = 0;
                shelfY += shelfHeight + options.VerticalGap;
                shelfHeight = 0;
            }

            foreach (var (id, (x, level)) in fam.Positions.OrderBy(p => p.Value.Level).ThenBy(p => p.Value.X))
            {
                nodes.Add(new LayoutNode(nodes.Count, id, shelfX + x, shelfY + level * rowStep, TreeNodeRole.Member, level, false, false, false));
            }

            shelfX += fam.Width;
            shelfHeight = Math.Max(shelfHeight, fam.Levels * rowStep - options.VerticalGap);
        }

        if (isolated.Count > 0)
        {
            var top = nodes.Count == 0 ? 0 : shelfY + shelfHeight + options.VerticalGap * 1.5;
            var columns = Math.Max(6, (int)(shelfWidth / step));
            for (var i = 0; i < isolated.Count; i++)
            {
                nodes.Add(new LayoutNode(nodes.Count, isolated[i], i % columns * step,
                    top + i / columns * (options.NodeHeight + options.HorizontalGap), TreeNodeRole.Member, -1, false, false, false));
            }
        }

        var keys = nodes.ToDictionary(n => n.Cat, n => n.Key);
        var edges = new List<LayoutEdge>();
        foreach (var n in nodes)
        {
            foreach (var p in graph.ParentsOf(n.Cat))
            {
                if (keys.TryGetValue(p, out var pk))
                {
                    edges.Add(new LayoutEdge(pk, n.Key));
                }
            }
        }

        return Normalize(nodes, edges, options);
    }

    private sealed record Family(Dictionary<CatId, (double X, int Level)> Positions, double Width, int Levels);

    /// <summary>Groups cats joined by any recorded parent link.</summary>
    private static List<List<CatId>> Components(PedigreeGraph graph, List<CatId> ids)
    {
        var all = ids.ToHashSet();
        var seen = new HashSet<CatId>();
        var result = new List<List<CatId>>();
        foreach (var start in ids.Order())
        {
            if (!seen.Add(start))
            {
                continue;
            }

            var comp = new List<CatId>();
            var stack = new Stack<CatId>([start]);
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                comp.Add(c);
                foreach (var n in graph.ParentsOf(c).Concat(graph.ChildrenOf(c)))
                {
                    if (all.Contains(n) && seen.Add(n))
                    {
                        stack.Push(n);
                    }
                }
            }

            result.Add(comp);
        }

        return result;
    }

    private static Family LayoutFamily(PedigreeGraph graph, List<CatId> ids, double step)
    {
        var level = ids.ToDictionary(id => id, id => graph.GenerationOf(id) ?? 0);

        // Founders (and ancestors without an entry) sit one row above their highest-placed kitten rather than all in
        // the top row, which keeps lines short. Kittens stay below both parents.
        foreach (var id in ids.Where(i => graph.ParentsOf(i).Count == 0))
        {
            var kids = graph.ChildrenOf(id).Where(level.ContainsKey).ToList();
            level[id] = kids.Count == 0 ? 0 : Math.Max(0, kids.Min(k => level[k]) - 1);
        }

        var minLevel = level.Values.Min();
        foreach (var id in ids)
        {
            level[id] -= minLevel;
        }

        var maxLevel = level.Values.Max();
        var rows = Enumerable.Range(0, maxLevel + 1).Select(l => ids.Where(i => level[i] == l).Order().ToList()).ToList();
        var x = new Dictionary<CatId, double>();
        foreach (var row in rows)
        {
            for (var i = 0; i < row.Count; i++)
            {
                x[row[i]] = i * step;
            }
        }

        for (var sweep = 0; sweep < 8; sweep++)
        {
            for (var l = 1; l <= maxLevel; l++)
            {
                Arrange(rows[l], id => graph.ParentsOf(id).Where(x.ContainsKey).Select(p => x[p]).ToList());
            }

            for (var l = maxLevel - 1; l >= 0; l--)
            {
                Arrange(rows[l], id => graph.ChildrenOf(id).Where(x.ContainsKey).Select(c => x[c]).ToList());
            }
        }

        // Final pass from the top so kittens sit under their parents.
        for (var l = 1; l <= maxLevel; l++)
        {
            Arrange(rows[l], id => graph.ParentsOf(id).Where(x.ContainsKey).Select(p => x[p]).ToList());
        }

        var left = x.Values.Min();
        var positions = ids.ToDictionary(id => id, id => (x[id] - left, level[id]));
        return new Family(positions, x.Values.Max() - left + step, maxLevel + 1); // width includes one gap

        void Arrange(List<CatId> row, Func<CatId, List<double>> neighbours)
        {
            // Order by the mean position of the linked cats in the neighbouring rows, then place without overlap
            // as close to that mean as possible.
            var wanted = row.ToDictionary(id => id, id => neighbours(id) is { Count: > 0 } n ? n.Average() : x[id]);
            row.Sort((a, b) => wanted[a] != wanted[b] ? wanted[a].CompareTo(wanted[b]) : a.CompareTo(b));
            var placed = new double[row.Count];
            for (var i = 0; i < row.Count; i++)
            {
                placed[i] = i == 0 ? wanted[row[i]] : Math.Max(wanted[row[i]], placed[i - 1] + step);
            }

            // Pull the row back so it is not pushed off to one side as a whole.
            var drift = row.Select((id, i) => placed[i] - wanted[id]).Average();
            for (var i = 0; i < row.Count; i++)
            {
                x[row[i]] = placed[i] - drift;
            }
        }
    }

    private static GenealogyLayout Normalize(List<LayoutNode> nodes, List<LayoutEdge> edges, TreeLayoutOptions o)
    {
        if (nodes.Count == 0)
        {
            return GenealogyLayout.Empty;
        }

        var minX = nodes.Min(n => n.X);
        var minY = nodes.Min(n => n.Y);
        var moved = nodes.Select(n => n with { X = n.X - minX + o.Margin, Y = n.Y - minY + o.Margin }).ToList();
        var width = moved.Max(n => n.X) + o.NodeWidth + o.Margin;
        var height = moved.Max(n => n.Y) + o.NodeHeight + o.Margin;
        return new GenealogyLayout(moved, edges, width, height);
    }
}
