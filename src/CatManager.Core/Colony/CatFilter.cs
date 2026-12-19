using CatManager.Core.Models;

namespace CatManager.Core.Colony;

/// <summary>Kind of relation for <see cref="CatRelationFilter"/>.</summary>
public enum RelationKind
{
    ParentOf,
    ChildOf,
    AncestorOf,
    DescendantOf,
}

/// <summary>Keep cats that are the <see cref="Kind"/> of <see cref="Cat"/> (e.g. AncestorOf X).</summary>
public sealed record CatRelationFilter(RelationKind Kind, CatId Cat);

/// <summary>
/// Registry filter. Every criterion is optional; a cat must satisfy all set criteria.
/// Text criteria match ids and game names, case-insensitive.
/// </summary>
public sealed record CatFilterCriteria
{
    public string? NameContains { get; init; }
    public IReadOnlyCollection<string>? Classes { get; init; }
    public IReadOnlyCollection<Sex>? Sexes { get; init; }
    public IReadOnlyCollection<CatStatus>? Statuses { get; init; }
    public int? MinGeneration { get; init; }
    public int? MaxGeneration { get; init; }
    public IReadOnlyDictionary<StatKind, int>? MinBaseStats { get; init; }
    public int? MinTotalBaseStats { get; init; }
    public double? MinInbreeding { get; init; }
    public double? MaxInbreeding { get; init; }
    public bool? HasMutation { get; init; }
    public bool? HasDisorder { get; init; }
    public string? MutationContains { get; init; }
    public string? DisorderContains { get; init; }
    public string? AbilityContains { get; init; }
    public string? PassiveContains { get; init; }
    public CatRelationFilter? Relation { get; init; }
    public bool FavoritesOnly { get; init; }
    public string? Tag { get; init; }

    public static CatFilterCriteria None { get; } = new();
}

/// <summary>User metadata the filter needs (favourites and tags), kept separate from game data.</summary>
public interface ICatMetadataLookup
{
    bool IsFavorite(CatId id);
    IReadOnlyCollection<string> TagsOf(CatId id);
}

public static class CatFilter
{
    /// <summary>True when the cat passes every criterion that is set (an unset criterion lets every cat through).</summary>
    public static bool Matches(CatOverview cat, CatFilterCriteria f, ColonyModel colony, ICatMetadataLookup? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(f);
        ArgumentNullException.ThrowIfNull(colony);
        var r = cat.Record;
        var catalog = colony.Catalog;

        if (!string.IsNullOrWhiteSpace(f.NameContains) && !Has(r.Name, f.NameContains))
        {
            return false;
        }

        if (f.Classes is { Count: > 0 } && !f.Classes.Contains(r.Collar))
        {
            return false;
        }

        if (f.Sexes is { Count: > 0 } && !f.Sexes.Contains(r.Sex))
        {
            return false;
        }

        if (f.Statuses is { Count: > 0 } && !f.Statuses.Contains(cat.Whereabouts.Status))
        {
            return false;
        }

        // Unknown generation never satisfies a generation bound.
        if ((f.MinGeneration is { } gmin && !(cat.Generation >= gmin)) || (f.MaxGeneration is { } gmax && !(cat.Generation <= gmax)))
        {
            return false;
        }

        if (f.MinBaseStats is not null && f.MinBaseStats.Any(kv => r.Stats.Heritable[kv.Key] < kv.Value))
        {
            return false;
        }

        if (f.MinTotalBaseStats is { } tmin && r.Stats.Heritable.Total < tmin)
        {
            return false;
        }

        if ((f.MinInbreeding is { } imin && cat.CoefficientOfInbreeding < imin) || (f.MaxInbreeding is { } imax && cat.CoefficientOfInbreeding > imax))
        {
            return false;
        }

        if (f.HasMutation is { } hm && (cat.Mutations.Count > 0) != hm)
        {
            return false;
        }

        if (f.HasDisorder is { } hd && (cat.Disorders.Count > 0) != hd)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(f.MutationContains)
            && !cat.Mutations.Any(m => Has(m.Info?.Label, f.MutationContains) || Has(m.Info?.Description, f.MutationContains)))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(f.DisorderContains)
            && !cat.Disorders.Any(d => Has(d.Id, f.DisorderContains) || Has(catalog.Passive(d.Id)?.Name, f.DisorderContains)))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(f.AbilityContains)
            && !cat.ActiveAbilities.Any(a => Has(a, f.AbilityContains) || Has(catalog.Ability(a)?.Name, f.AbilityContains)))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(f.PassiveContains)
            && !cat.Passives.Any(p => Has(p.Id, f.PassiveContains) || Has(catalog.Passive(p.Id)?.Name, f.PassiveContains)))
        {
            return false;
        }

        if (f.Relation is { } rel && !Related(colony.Graph, cat.Id, rel.Kind, rel.Cat))
        {
            return false;
        }

        if (f.FavoritesOnly && metadata?.IsFavorite(cat.Id) != true)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(f.Tag) && !(metadata?.TagsOf(cat.Id).Any(t => string.Equals(t, f.Tag.Trim(), StringComparison.OrdinalIgnoreCase)) ?? false))
        {
            return false;
        }

        return true;
    }

    /// <summary>Is <paramref name="candidate"/> the <paramref name="kind"/> of <paramref name="target"/>?</summary>
    public static bool Related(PedigreeGraph graph, CatId candidate, RelationKind kind, CatId target)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return kind switch
        {
            RelationKind.ParentOf => graph.ParentsOf(target).Contains(candidate),
            RelationKind.ChildOf => graph.ParentsOf(candidate).Contains(target),
            RelationKind.AncestorOf => graph.AncestorsOf(target).Contains(candidate),
            RelationKind.DescendantOf => graph.DescendantsOf(target).Contains(candidate),
            _ => false,
        };
    }

    private static bool Has(string? text, string needle) => text?.Contains(needle.Trim(), StringComparison.OrdinalIgnoreCase) == true;
}
