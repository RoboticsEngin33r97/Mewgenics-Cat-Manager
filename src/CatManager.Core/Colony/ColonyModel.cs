using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Core.Colony;

/// <summary>A body part (or the fur) that holds a mutation-table entry, with game data when available.</summary>
/// <param name="Info">Null when the game data is unavailable or has no such entry.</param>
public sealed record CatMutation(string Part, MutationGroup Group, int Index, MutationInfo? Info)
{
    /// <summary>Birth defect per game data; without game data only a missing part (-2) is known to be a defect.</summary>
    public bool? IsBirthDefect => Info is not null ? Info.Kind == MutationKind.BirthDefect : Index < 0 ? true : null;
}

/// <summary>Everything the registry and detail views show about one cat, derived from a snapshot.</summary>
public sealed record CatOverview
{
    public required CatRecord Record { get; init; }
    public required CatWhereabouts Whereabouts { get; init; }
    public required int? Generation { get; init; }
    public required int? PedigreeDepth { get; init; }
    public required bool ParentageKnown { get; init; }
    public required IReadOnlyList<CatId> Parents { get; init; }
    public required IReadOnlyList<CatId> Children { get; init; }
    public required long? AgeDays { get; init; }
    public required IReadOnlyList<CatMutation> Mutations { get; init; }
    public required IReadOnlyList<string> ActiveAbilities { get; init; }
    public required IReadOnlyList<PassiveSlot> Passives { get; init; }
    public required IReadOnlyList<PassiveSlot> Disorders { get; init; }

    public CatId Id => Record.Id;
    public string Name => Record.Name;

    /// <summary>The game's COI for this cat (from the save, computed by the game).</summary>
    public double CoefficientOfInbreeding => Record.CoefficientOfInbreeding;
}

/// <summary>A loaded save with its derived graph and per-cat overviews.</summary>
public sealed class ColonyModel
{
    private ColonyModel(SaveSnapshot snapshot, PedigreeGraph graph, IReadOnlyDictionary<CatId, CatOverview> cats, IGameCatalog catalog)
    {
        Snapshot = snapshot;
        Graph = graph;
        Cats = cats;
        Catalog = catalog;
    }

    public SaveSnapshot Snapshot { get; }
    public PedigreeGraph Graph { get; }
    public IReadOnlyDictionary<CatId, CatOverview> Cats { get; }
    public IGameCatalog Catalog { get; }

    /// <summary>Builds the colony from a parsed save: one overview per cat with resolved status, generation, relatives and game names.</summary>
    public static ColonyModel Build(SaveSnapshot snapshot, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(catalog);
        var graph = new PedigreeGraph(snapshot.Pedigree, snapshot.Cats.Keys);
        var rooms = snapshot.House.GroupBy(h => h.Cat).ToDictionary(g => g.Key, g => g.First().Room);
        var party = snapshot.Adventure?.Members.ToHashSet() ?? [];
        var cats = new Dictionary<CatId, CatOverview>();
        foreach (var r in snapshot.Cats.Values)
        {
            cats[r.Id] = new CatOverview
            {
                Record = r,
                Whereabouts = CatStatusResolver.Resolve(r, rooms.GetValueOrDefault(r.Id), party.Contains(r.Id)),
                Generation = graph.GenerationOf(r.Id),
                PedigreeDepth = graph.PedigreeDepth(r.Id),
                ParentageKnown = graph.HasPedigree(r.Id),
                Parents = graph.ParentsOf(r.Id),
                Children = graph.ChildrenOf(r.Id),
                AgeDays = snapshot.CurrentDay is { } day ? day - r.Birthday : null,
                Mutations = MutationsOf(r, catalog),
                ActiveAbilities = r.Abilities.Accessible.Where(a => !CatAbilities.IsEmpty(a)).ToList(),
                Passives = r.Abilities.Passives.Where(p => !CatAbilities.IsEmpty(p.Id)).ToList(),
                Disorders = r.Abilities.DisorderSlots.Where(p => !CatAbilities.IsEmpty(p.Id)).ToList(),
            };
        }

        return new ColonyModel(snapshot, graph, cats, catalog);
    }

    /// <summary>Mutation-table entries on the cat's 14 body parts plus fur texture.</summary>
    public static IReadOnlyList<CatMutation> MutationsOf(CatRecord cat, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        var list = new List<CatMutation>();
        foreach (var part in cat.Appearance.Parts.Where(p => p.IsMutationTableEntry))
        {
            var group = MutationGroups.Of(part.Slot);
            list.Add(new CatMutation(part.Slot.ToString(), group, part.PartIndex, catalog.Mutation(group, part.PartIndex)));
        }

        if (cat.Appearance.FurTextureIndex >= BodyPart.MutationThreshold)
        {
            var idx = cat.Appearance.FurTextureIndex;
            list.Add(new CatMutation("Fur", MutationGroup.Texture, idx, catalog.Mutation(MutationGroup.Texture, idx)));
        }

        return list;
    }
}
