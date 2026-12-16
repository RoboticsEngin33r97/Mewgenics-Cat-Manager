using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class GenealogyLayoutTests
{
    private static CatId C(long id) => new(id);

    private static PedigreeGraph Graph(params (long Child, long A, long B)[] rows)
    {
        var p = new PedigreeData(
            rows.ToDictionary(r => C(r.Child), r => new PedigreeEntry(C(r.Child), r.A == 0 ? null : C(r.A), r.B == 0 ? null : C(r.B), 0)),
            [], new HashSet<CatId>());
        return new PedigreeGraph(p, rows.Select(r => C(r.Child)));
    }

    // 1×2 → 3, 4 (siblings); 3×5 → 6; 6×4 → 7 (4 is both aunt and parent: 4's line repeats); 7 has kitten 8 with 9.
    private static readonly PedigreeGraph Family = Graph(
        (1, 0, 0), (2, 0, 0), (5, 0, 0), (9, 0, 0), (3, 1, 2), (4, 1, 2), (6, 3, 5), (7, 6, 4), (8, 7, 9));

    private static readonly TreeLayoutOptions Options = new() { AncestorGenerations = 10, DescendantGenerations = 10 };

    private static void AssertNoOverlap(GenealogyLayout layout, TreeLayoutOptions o)
    {
        foreach (var a in layout.Nodes)
        {
            foreach (var b in layout.Nodes.Where(b => b.Key > a.Key))
            {
                var apart = Math.Abs(a.X - b.X) >= o.NodeWidth - 0.01 || Math.Abs(a.Y - b.Y) >= o.NodeHeight - 0.01;
                Assert.True(apart, $"cards {a.Cat} and {b.Cat} overlap at ({a.X},{a.Y}) / ({b.X},{b.Y})");
            }
        }

        Assert.All(layout.Nodes, n => Assert.True(n.X >= 0 && n.Y >= 0 && n.X + o.NodeWidth <= layout.Width && n.Y + o.NodeHeight <= layout.Height));
    }

    [Fact]
    public void Individual_tree_puts_ancestors_above_and_descendants_below()
    {
        var layout = GenealogyLayouts.Individual(Family, C(7), Options);
        var focus = Assert.Single(layout.Nodes, n => n.Role == TreeNodeRole.Focus);
        Assert.Equal(C(7), focus.Cat);
        Assert.All(layout.Nodes.Where(n => n.Role == TreeNodeRole.Ancestor), n => Assert.True(n.Y < focus.Y));
        Assert.All(layout.Nodes.Where(n => n.Role == TreeNodeRole.Descendant), n => Assert.True(n.Y > focus.Y));
        Assert.Equal([C(8)], layout.Nodes.Where(n => n.Role == TreeNodeRole.Descendant).Select(n => n.Cat));
        AssertNoOverlap(layout, Options);

        // 1 and 2 are reached through 6→3 and through 4: they and nothing else are marked as repeats.
        var repeats = layout.Nodes.Where(n => n.IsRepeat).Select(n => n.Cat).Distinct().Order().ToList();
        Assert.Equal([C(1), C(2)], repeats);

        // Every edge joins a parent card with its kitten's card.
        var byKey = layout.Nodes.ToDictionary(n => n.Key);
        Assert.All(layout.Edges, e => Assert.Contains(byKey[e.ParentKey].Cat, Family.ParentsOf(byKey[e.ChildKey].Cat)));
    }

    [Fact]
    public void Depth_limits_and_toggles_control_what_is_shown()
    {
        var shallow = GenealogyLayouts.Individual(Family, C(7), Options with { AncestorGenerations = 1, DescendantGenerations = 0 });
        Assert.Equal([C(4), C(6), C(7)], shallow.Nodes.Select(n => n.Cat).Order());
        Assert.True(shallow.Nodes.Single(n => n.Cat == C(6)).CanToggle);
        Assert.False(shallow.Nodes.Single(n => n.Cat == C(6)).IsOpen);

        var opened = GenealogyLayouts.Individual(Family, C(7), Options with
        {
            AncestorGenerations = 1,
            DescendantGenerations = 0,
            ToggledAncestors = new HashSet<CatId> { C(6) },
        });
        Assert.Contains(opened.Nodes, n => n.Cat == C(5));
        Assert.Contains(opened.Nodes, n => n.Cat == C(3));
        Assert.DoesNotContain(opened.Nodes, n => n.Cat == C(1)); // 3's parents stay closed
    }

    [Fact]
    public void Siblings_sit_beside_the_focus_and_link_to_shared_parents()
    {
        var layout = GenealogyLayouts.Individual(Family, C(3), Options);
        var focus = layout.Nodes.Single(n => n.Role == TreeNodeRole.Focus);
        var sib = Assert.Single(layout.Nodes, n => n.Role == TreeNodeRole.Sibling);
        Assert.Equal(C(4), sib.Cat);
        Assert.Equal(focus.Y, sib.Y);
        Assert.Equal(2, layout.Edges.Count(e => e.ChildKey == sib.Key));
        AssertNoOverlap(layout, Options);
    }

    [Fact]
    public void Colony_rows_follow_generations()
    {
        var layout = GenealogyLayouts.Colony(Family, [], Options);
        Assert.Equal(9, layout.Nodes.Count);
        var byKey = layout.Nodes.ToDictionary(n => n.Key);
        Assert.All(layout.Edges, e => Assert.True(byKey[e.ParentKey].Y < byKey[e.ChildKey].Y));
        Assert.Equal(10, layout.Edges.Count); // 5 kittens with two parents each
        AssertNoOverlap(layout, Options);
    }

    [RealSaveFact("steamcampaign01.sav")]
    public async Task Colony_layout_of_the_real_save_has_no_overlap()
    {
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var graph = new PedigreeGraph(snapshot.Pedigree, snapshot.Cats.Keys);
        var layout = GenealogyLayouts.Colony(graph, snapshot.Cats.Keys, Options);
        Assert.True(layout.Nodes.Count >= snapshot.Cats.Count);
        AssertNoOverlap(layout, Options);
        Assert.True(layout.Width < 30_000, $"width {layout.Width}");
    }
}
