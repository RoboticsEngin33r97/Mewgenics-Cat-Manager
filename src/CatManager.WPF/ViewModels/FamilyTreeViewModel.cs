using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>How a card is emphasised; later values win.</summary>
public enum NodeHighlight
{
    Normal,
    Dimmed,
    Ancestor,
    Descendant,
    OnPath,
    Common,
    Compare,
    Focus,
}

/// <summary>A common ancestor of the focus and compare cats, as shown in the side panel.</summary>
public sealed record CommonAncestorRow(CatId Id, string Name, string Contribution, string Detail, IReadOnlyList<string> Paths);

public sealed partial class TreeNodeViewModel : ObservableObject
{
    public required int Key { get; init; }
    public required CatId Cat { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
    public required string Name { get; init; }
    public required string Subtitle { get; init; }

    /// <summary>Drawn as the game's sex icon before the subtitle; null for a cat without a record.</summary>
    public Sex? Sex { get; init; }
    public required string StatusText { get; init; }
    public required CatStatus? Status { get; init; }
    public required bool HasRecord { get; init; }
    public required TreeNodeRole Role { get; init; }
    public required bool CanToggle { get; init; }
    public required bool IsOpen { get; init; }
    public required bool IsRepeat { get; init; }
    public required string Tooltip { get; init; }

    /// <summary>Toggle sits on the top edge for ancestors, on the bottom edge for descendants.</summary>
    public bool ToggleOnTop => Role == TreeNodeRole.Ancestor;
    public bool ToggleOnBottom => Role == TreeNodeRole.Descendant;
    public string ToggleGlyph => IsOpen ? "–" : "+";
    public string ToggleTooltip => (IsOpen ? "Hide " : "Show ") + (Role == TreeNodeRole.Ancestor ? "parents" : "children");
    public bool IsDead => Status == CatStatus.Dead;

    /// <summary>The look of a living cat, for the blinking portrait.</summary>
    [ObservableProperty] public partial CatManager.Core.Models.CatAppearance? LiveAppearance { get; set; }

    [ObservableProperty] public partial ImageSource? Portrait { get; set; }
    [ObservableProperty] public partial NodeHighlight Highlight { get; set; }
}

/// <summary>
/// Individual family tree (ancestors above, descendants below, siblings beside) and the whole colony's genealogy,
/// both from recorded parentage only. Selecting a second cat shows how the two are related (Wright's method).
/// </summary>
public sealed partial class FamilyTreeViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly PortraitService _portraits;
    private readonly HashSet<CatId> _toggledUp = [];
    private readonly HashSet<CatId> _toggledDown = [];
    private bool _suspend;
    private int _portraitGeneration;
    private GenealogyLayout _layout = GenealogyLayout.Empty;
    private RelationshipAnalysis? _relation;

    public const double NodeWidth = 176;
    public const double NodeHeight = 64;

    public FamilyTreeViewModel(ColonyService colony, PortraitService portraits)
    {
        _colony = colony;
        _portraits = portraits;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                OnColonyChanged();
            }
        };
        OnColonyChanged();
    }

    /// <summary>Double-click on a card.</summary>
    public event EventHandler<CatId>? DetailsRequested;

    /// <summary>Open the Breeding Planner with the focus and compare cats.</summary>
    public event EventHandler<(CatId A, CatId B)>? BreedingRequested;

    /// <summary>The view should fit the drawing to the window (after a new layout).</summary>
    public event EventHandler? FitRequested;

    /// <summary>The view should centre on this point of the drawing.</summary>
    public event EventHandler<Point>? CenterRequested;

    public ObservableCollection<CatChoice> Choices { get; } = [];
    public ObservableCollection<CatChoice> CompareChoices { get; } = [];
    public ObservableCollection<TreeNodeViewModel> Nodes { get; } = [];
    public ObservableCollection<KeyValueRow> FocusFacts { get; } = [];
    public ObservableCollection<KeyValueRow> RelationFacts { get; } = [];
    public ObservableCollection<CommonAncestorRow> CommonAncestors { get; } = [];

    [ObservableProperty] public partial bool HasColony { get; private set; }
    [ObservableProperty] public partial bool IsColonyMode { get; set; }
    [ObservableProperty] public partial CatChoice? Focus { get; set; }
    [ObservableProperty] public partial CatChoice? Compare { get; set; }
    [ObservableProperty] public partial int AncestorGenerations { get; set; } = 3;
    [ObservableProperty] public partial int DescendantGenerations { get; set; } = 2;
    [ObservableProperty] public partial bool ShowSiblings { get; set; } = true;
    [ObservableProperty] public partial double CanvasWidth { get; private set; }
    [ObservableProperty] public partial double CanvasHeight { get; private set; }
    [ObservableProperty] public partial Geometry? Edges { get; private set; }
    [ObservableProperty] public partial Geometry? LineageEdges { get; private set; }
    [ObservableProperty] public partial Geometry? PathEdges { get; private set; }
    [ObservableProperty] public partial bool HasRelation { get; private set; }
    [ObservableProperty] public partial string RelationTitle { get; private set; } = "";
    [ObservableProperty] public partial string RelationNote { get; private set; } = "";
    [ObservableProperty] public partial string Summary { get; private set; } = "";

    public bool IsIndividualMode
    {
        get => !IsColonyMode;
        set => IsColonyMode = !value;
    }

    /// <summary>Show a cat as the focus of the individual tree (from other pages).</summary>
    public void ShowCat(CatId id)
    {
        if (Choices.FirstOrDefault(c => c.Id == id) is { } choice)
        {
            _suspend = true;
            IsColonyMode = false;
            _suspend = false;
            Focus = choice;
            if (Focus == choice)
            {
                Rebuild(fit: true);
            }
        }
    }

    partial void OnIsColonyModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIndividualMode));
        if (!_suspend)
        {
            Rebuild(fit: true);
        }
    }

    partial void OnFocusChanged(CatChoice? value)
    {
        if (_suspend)
        {
            return;
        }

        UpdateRelation();
        if (IsColonyMode)
        {
            ApplyHighlights();
            if (value is not null && Nodes.FirstOrDefault(n => n.Cat == value.Id) is { } node)
            {
                CenterRequested?.Invoke(this, new Point(node.X + NodeWidth / 2, node.Y + NodeHeight / 2));
            }
        }
        else
        {
            _toggledUp.Clear();
            _toggledDown.Clear();
            Rebuild(fit: true);
        }
    }

    partial void OnCompareChanged(CatChoice? value)
    {
        if (!_suspend)
        {
            UpdateRelation();
            ApplyHighlights();
        }
    }

    partial void OnAncestorGenerationsChanged(int value) => RebuildIfIndividual();

    partial void OnDescendantGenerationsChanged(int value) => RebuildIfIndividual();

    partial void OnShowSiblingsChanged(bool value) => RebuildIfIndividual();

    private void RebuildIfIndividual()
    {
        if (!IsColonyMode && !_suspend)
        {
            _toggledUp.Clear();
            _toggledDown.Clear();
            Rebuild(fit: true);
        }
    }

    [RelayCommand]
    private void SelectNode(TreeNodeViewModel? node)
    {
        if (node is not null && Choices.FirstOrDefault(c => c.Id == node.Cat) is { } choice)
        {
            Focus = choice;
        }
    }

    [RelayCommand]
    private void CompareNode(TreeNodeViewModel? node)
    {
        if (node is null)
        {
            return;
        }

        Compare = Compare?.Id == node.Cat ? CompareChoices[0] : CompareChoices.FirstOrDefault(c => c.Id == node.Cat);
    }

    [RelayCommand]
    private void ToggleNode(TreeNodeViewModel? node)
    {
        if (node is null || !node.CanToggle)
        {
            return;
        }

        var set = node.Role == TreeNodeRole.Ancestor ? _toggledUp : _toggledDown;
        if (!set.Remove(node.Cat))
        {
            set.Add(node.Cat);
        }

        Rebuild(fit: false);
    }

    [RelayCommand]
    private void OpenDetails(TreeNodeViewModel? node)
    {
        if (node is { HasRecord: true })
        {
            DetailsRequested?.Invoke(this, node.Cat);
        }
    }

    [RelayCommand]
    private void SelectAncestor(CommonAncestorRow? row)
    {
        if (row is not null && Nodes.FirstOrDefault(n => n.Cat == row.Id) is { } node)
        {
            CenterRequested?.Invoke(this, new Point(node.X + NodeWidth / 2, node.Y + NodeHeight / 2));
        }
    }

    [RelayCommand]
    private void ClearCompare() => Compare = CompareChoices.FirstOrDefault();

    [RelayCommand]
    private void PlanBreeding()
    {
        if (Focus is { } f && Compare is { } c && c.Id.Value >= 0 && c.Id != f.Id)
        {
            BreedingRequested?.Invoke(this, (f.Id, c.Id));
        }
    }

    [RelayCommand]
    private void SwapCats()
    {
        if (Focus is { } f && Compare is { } c && c.Id.Value >= 0)
        {
            _suspend = true;
            Compare = CompareChoices.FirstOrDefault(x => x.Id == f.Id);
            _suspend = false;
            Focus = Choices.FirstOrDefault(x => x.Id == c.Id);
        }
    }

    [RelayCommand]
    private void Fit() => FitRequested?.Invoke(this, EventArgs.Empty);

    private void OnColonyChanged()
    {
        var colony = _colony.Colony;
        HasColony = colony is not null;
        var keepFocus = Focus?.Id;
        var keepCompare = Compare?.Id;
        _suspend = true;
        Choices.Clear();
        CompareChoices.Clear();
        CompareChoices.Add(new CatChoice(new CatId(-1), "(none)"));
        if (colony is not null)
        {
            foreach (var c in colony.Cats.Values.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Id))
            {
                var choice = new CatChoice(c.Id, $"{c.Name} (#{c.Id}) – {Formatting.Status(c.Whereabouts)}") { Sex = c.Record.Sex };
                Choices.Add(choice);
                CompareChoices.Add(choice);
            }
        }

        Focus = Choices.FirstOrDefault(c => c.Id == keepFocus) ?? DefaultFocus(colony);
        Compare = CompareChoices.FirstOrDefault(c => c.Id == keepCompare) ?? CompareChoices[0];
        _suspend = false;
        _toggledUp.Clear();
        _toggledDown.Clear();
        UpdateRelation();
        Rebuild(fit: true);
    }

    /// <summary>The living cat with the longest recorded ancestry, so the first view shows something.</summary>
    private CatChoice? DefaultFocus(ColonyModel? colony)
    {
        if (colony is null)
        {
            return null;
        }

        var best = colony.Cats.Values
            .OrderBy(c => c.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure ? 0 : 1)
            .ThenByDescending(c => c.PedigreeDepth ?? -1)
            .ThenByDescending(c => c.Id)
            .FirstOrDefault();
        return best is null ? null : Choices.FirstOrDefault(c => c.Id == best.Id);
    }

    private void Rebuild(bool fit)
    {
        var colony = _colony.Colony;
        Nodes.Clear();
        if (colony is null || (!IsColonyMode && Focus is null))
        {
            _layout = GenealogyLayout.Empty;
            CanvasWidth = CanvasHeight = 0;
            Edges = LineageEdges = PathEdges = null;
            Summary = colony is null ? "No save loaded." : "Choose a cat.";
            return;
        }

        var options = new TreeLayoutOptions
        {
            AncestorGenerations = AncestorGenerations,
            DescendantGenerations = DescendantGenerations,
            ShowSiblings = ShowSiblings,
            ToggledAncestors = _toggledUp,
            ToggledDescendants = _toggledDown,
            NodeWidth = NodeWidth,
            NodeHeight = NodeHeight,
            HorizontalGap = IsColonyMode ? 18 : 14,
            VerticalGap = IsColonyMode ? 90 : 56,
        };
        _layout = IsColonyMode
            ? GenealogyLayouts.Colony(colony.Graph, colony.Cats.Keys, options)
            : GenealogyLayouts.Individual(colony.Graph, Focus!.Id, options);
        CanvasWidth = _layout.Width;
        CanvasHeight = _layout.Height;

        foreach (var n in _layout.Nodes)
        {
            Nodes.Add(MakeNode(colony, n));
        }

        var cards = _layout.Nodes.Count;
        var distinct = _layout.Nodes.Select(n => n.Cat).Distinct().Count();
        Summary = IsColonyMode
            ? $"{distinct} cats in {_layout.Nodes.Select(n => n.Level).Distinct().Count()} generation rows, {_layout.Edges.Count} parent links."
            : $"{distinct} cats on {cards} cards." + (cards > distinct ? " Cats marked ↻ are reached by more than one line." : "");

        ApplyHighlights();
        _ = LoadPortraitsAsync(colony, Nodes.ToList(), ++_portraitGeneration);
        if (fit)
        {
            FitRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private TreeNodeViewModel MakeNode(ColonyModel colony, LayoutNode n)
    {
        if (colony.Cats.TryGetValue(n.Cat, out var cat))
        {
            var r = cat.Record;
            var className = colony.Catalog.ClassName(r.Collar) ?? r.Collar;
            var gen = cat.Generation is { } g ? "Gen " + g.ToString(CultureInfo.InvariantCulture) : "Gen ?";
            var status = Formatting.Status(cat.Whereabouts);
            return new TreeNodeViewModel
            {
                Key = n.Key,
                Cat = n.Cat,
                X = n.X,
                Y = n.Y,
                Name = r.Name,
                Subtitle = $"{gen} · {className}",
                Sex = r.Sex,
                StatusText = (cat.Whereabouts.Status == CatStatus.Dead ? "† " : "") + status,
                Status = cat.Whereabouts.Status,
                HasRecord = true,
                Role = n.Role,
                CanToggle = n.CanToggle && n.Role is TreeNodeRole.Ancestor or TreeNodeRole.Descendant,
                IsOpen = n.IsOpen,
                IsRepeat = n.IsRepeat,
                Tooltip = $"{r.Name} (#{r.Id}) · {status}\nInbreeding {Formatting.Percent(r.CoefficientOfInbreeding)}\nClick: focus · Ctrl+click: compare · Double-click: details",
            };
        }

        return new TreeNodeViewModel
        {
            Key = n.Key,
            Cat = n.Cat,
            X = n.X,
            Y = n.Y,
            Name = $"#{n.Cat}",
            Subtitle = "No cat record",
            StatusText = "Known only from the pedigree",
            Status = null,
            HasRecord = false,
            Role = n.Role,
            CanToggle = n.CanToggle && n.Role is TreeNodeRole.Ancestor or TreeNodeRole.Descendant,
            IsOpen = n.IsOpen,
            IsRepeat = n.IsRepeat,
            Tooltip = $"Cat #{n.Cat} appears as a parent in the pedigree, but the save has no record of it.",
        };
    }

    private async Task LoadPortraitsAsync(ColonyModel colony, List<TreeNodeViewModel> nodes, int generation)
    {
        foreach (var node in nodes)
        {
            if (generation != _portraitGeneration)
            {
                return;
            }

            if (colony.Cats.TryGetValue(node.Cat, out var cat))
            {
                node.LiveAppearance = cat.Whereabouts.Status == CatStatus.Dead ? null : CatManager.WPF.Portraits.CatColours.Of(cat.Record);
                node.Portrait = await _portraits.GetAsync(cat, wholeBody: false);
            }
        }
    }

    private void UpdateRelation()
    {
        FocusFacts.Clear();
        RelationFacts.Clear();
        CommonAncestors.Clear();
        _relation = null;
        HasRelation = false;
        var colony = _colony.Colony;
        var kin = _colony.Kinship;
        if (colony is null || kin is null || Focus is null)
        {
            return;
        }

        var f = Focus.Id;
        var graph = colony.Graph;
        var completeness = PedigreeCompleteness.Of(kin, f);
        var ours = kin.InbreedingOf(f);
        var game = colony.Cats.TryGetValue(f, out var fc) ? fc.CoefficientOfInbreeding : (double?)null;
        FocusFacts.Add(new("Inbreeding (Wright)", ours is { } o ? $"{Formatting.Percent(o)} – {InbreedingRiskScale.Label(InbreedingRiskScale.Of(o))}" : "unknown (no pedigree entry)"));
        if (game is { } gv)
        {
            FocusFacts.Add(new("Game's stored value", Formatting.Percent(gv) + (ours is { } o2 ? Math.Abs(o2 - gv) < 1e-9 ? " ✓ same" : " ✗ differs" : "")));
        }

        FocusFacts.Add(new("Pedigree", ConfidenceText(completeness)));
        FocusFacts.Add(new("Recorded depth", $"{completeness.Depth} generation(s), complete for {completeness.CompleteDepth}"));
        FocusFacts.Add(new("Lines ending at founders", completeness.FounderLines.ToString(CultureInfo.InvariantCulture)
            + (completeness.UnknownLines > 0 ? $", {completeness.UnknownLines} at unrecorded cats" : "")));
        FocusFacts.Add(new("Ancestors / descendants", $"{graph.AncestorsOf(f).Count} / {graph.DescendantsOf(f).Count}"));
        FocusFacts.Add(new("Siblings", graph.SiblingsOf(f).Count.ToString(CultureInfo.InvariantCulture)));

        if (Compare is not { } cmp || cmp.Id.Value < 0)
        {
            RelationTitle = "";
            return;
        }

        if (cmp.Id == f)
        {
            RelationTitle = "Same cat";
            RelationNote = "Choose a different cat to compare.";
            HasRelation = true;
            return;
        }

        var analysis = new RelationshipAnalyzer(kin).Analyze(f, cmp.Id);
        _relation = analysis;
        HasRelation = true;
        string Name(CatId id) => colony.Cats.TryGetValue(id, out var c) ? c.Name : $"#{id}";
        RelationTitle = $"{Name(f)} and {Name(cmp.Id)}";
        RelationFacts.Add(new("Kinship φ", Formatting.Percent(analysis.Kinship)));
        RelationFacts.Add(new("A kitten's inbreeding", $"{Formatting.Percent(analysis.OffspringInbreeding)} – {InbreedingRiskScale.Label(analysis.Risk)}"));
        RelationFacts.Add(new("Relatedness r", analysis.Relatedness is { } rel ? Formatting.Percent(rel) : "unknown"));
        RelationFacts.Add(new("Relationship", Describe(graph, f, cmp.Id)));
        RelationFacts.Add(new("Shared ancestors", analysis.CommonAncestors.Count.ToString(CultureInfo.InvariantCulture)));
        var worst = (PedigreeConfidence)Math.Min((int)analysis.CompletenessA.Confidence, (int)analysis.CompletenessB.Confidence);
        RelationFacts.Add(new("Confidence", worst switch
        {
            PedigreeConfidence.Complete => "Both pedigrees reach recorded founders",
            PedigreeConfidence.Partial => "Some lines stop at cats without a record; those count as unrelated",
            _ => "A cat has no pedigree entry",
        }));

        foreach (var ca in analysis.CommonAncestors)
        {
            var paths = ca.Paths.Select(p =>
                string.Join(" → ", p.FromA.Select(Name)) + "  ·  " + string.Join(" → ", p.FromB.Select(Name))).ToList();
            var detail = $"{ca.Paths.Count} path(s), shortest {ca.Paths.Min(p => p.Steps)} step(s)"
                         + (ca.AncestorInbreeding is > 0 ? $", itself {Formatting.Percent(ca.AncestorInbreeding.Value)} inbred" : "");
            CommonAncestors.Add(new CommonAncestorRow(ca.Ancestor, Name(ca.Ancestor), Formatting.Percent(ca.Contribution), detail, paths));
        }

        RelationNote = analysis.CommonAncestors.Count == 0
            ? "No shared ancestor is recorded: a kitten would not be inbred."
            : analysis.PathsTruncated
                ? "Too many lines to list them all; the kinship value is still exact."
                : Math.Abs(analysis.PathSum - analysis.Kinship) > 1e-9
                    ? "The listed lines do not add up to the kinship because part of the pedigree is missing."
                    : "Each line adds ½^(steps+1) × (1 + the ancestor's own inbreeding); the lines add up to φ.";
    }

    private static string ConfidenceText(PedigreeCompleteness c) => c.Confidence switch
    {
        PedigreeConfidence.Complete => "Complete back to recorded founders",
        PedigreeConfidence.Partial => "Partial: some lines stop at unrecorded cats",
        _ => "No pedigree entry",
    };

    /// <summary>Plain-language relationship for close kin, from recorded parentage.</summary>
    private static string Describe(PedigreeGraph g, CatId a, CatId b)
    {
        var pa = g.ParentsOf(a);
        var pb = g.ParentsOf(b);
        if (pa.Contains(b) || pb.Contains(a))
        {
            return "Parent and kitten";
        }

        var shared = pa.Intersect(pb).Count();
        if (shared >= 2 || (shared == 1 && pa.Count == 1 && pb.Count == 1))
        {
            return "Full siblings";
        }

        if (shared == 1)
        {
            return "Half siblings";
        }

        var ancA = g.AncestorsOf(a);
        var ancB = g.AncestorsOf(b);
        if (ancA.Contains(b) || ancB.Contains(a))
        {
            return ancA.Contains(b) ? "Second cat is an ancestor of the first" : "First cat is an ancestor of the second";
        }

        if (pa.Any(p => g.ParentsOf(p).Intersect(pb).Any()) || pb.Any(p => g.ParentsOf(p).Intersect(pa).Any()))
        {
            return "Aunt/uncle and niece/nephew";
        }

        if (pa.Any(x => pb.Any(y => g.ParentsOf(x).Intersect(g.ParentsOf(y)).Any())))
        {
            return "Cousins";
        }

        return ancA.Overlaps(ancB) ? "Distant relatives" : "No recorded relationship";
    }

    private void ApplyHighlights()
    {
        var colony = _colony.Colony;
        if (colony is null || _layout.Nodes.Count == 0)
        {
            return;
        }

        var focus = Focus?.Id;
        var compare = Compare is { } c && c.Id.Value >= 0 ? c.Id : (CatId?)null;
        var common = _relation?.CommonAncestors.Select(a => a.Ancestor).ToHashSet() ?? [];
        var pathLinks = new HashSet<(CatId Parent, CatId Child)>();
        var onPath = new HashSet<CatId>();
        foreach (var p in _relation?.CommonAncestors.SelectMany(a => a.Paths) ?? [])
        {
            foreach (var line in new[] { p.FromA, p.FromB })
            {
                onPath.UnionWith(line);
                for (var i = 0; i + 1 < line.Count; i++)
                {
                    pathLinks.Add((line[i + 1], line[i]));
                }
            }
        }

        var ancestors = focus is { } f1 ? colony.Graph.AncestorsOf(f1) : new HashSet<CatId>();
        var descendants = focus is { } f2 ? colony.Graph.DescendantsOf(f2) : new HashSet<CatId>();
        foreach (var n in Nodes)
        {
            n.Highlight =
                n.Cat == focus ? NodeHighlight.Focus
                : n.Cat == compare ? NodeHighlight.Compare
                : common.Contains(n.Cat) ? NodeHighlight.Common
                : onPath.Contains(n.Cat) ? NodeHighlight.OnPath
                : !IsColonyMode ? NodeHighlight.Normal
                : ancestors.Contains(n.Cat) ? NodeHighlight.Ancestor
                : descendants.Contains(n.Cat) ? NodeHighlight.Descendant
                : focus is null ? NodeHighlight.Normal
                : NodeHighlight.Dimmed;
        }

        // Edge sets: drawn once each, from the bottom middle of the parent card to the top middle of the kitten card.
        var byKey = _layout.Nodes.ToDictionary(n => n.Key);
        var plain = new StreamGeometry();
        var lineage = new StreamGeometry();
        var path = new StreamGeometry();
        using (var gp = plain.Open())
        using (var gl = lineage.Open())
        using (var gpath = path.Open())
        {
            foreach (var e in _layout.Edges)
            {
                var parent = byKey[e.ParentKey];
                var child = byKey[e.ChildKey];
                var ctx = pathLinks.Contains((parent.Cat, child.Cat)) ? gpath
                    : IsColonyMode && focus is not null && IsLineage(parent.Cat, child.Cat) ? gl
                    : gp;
                var start = new Point(parent.X + NodeWidth / 2, parent.Y + NodeHeight);
                var end = new Point(child.X + NodeWidth / 2, child.Y);
                if (child.Role == TreeNodeRole.Sibling)
                {
                    end = new Point(child.X + NodeWidth / 2, child.Y);
                }

                var mid = (start.Y + end.Y) / 2;
                ctx.BeginFigure(start, false, false);
                ctx.BezierTo(new Point(start.X, mid), new Point(end.X, mid), end, true, true);
            }
        }

        plain.Freeze();
        lineage.Freeze();
        path.Freeze();
        Edges = plain;
        LineageEdges = lineage;
        PathEdges = path;

        bool IsLineage(CatId parent, CatId child) =>
            (child == focus || ancestors.Contains(child)) && ancestors.Contains(parent)
            || (parent == focus || descendants.Contains(parent)) && descendants.Contains(child);
    }
}
