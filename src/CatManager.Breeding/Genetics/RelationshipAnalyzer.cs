using CatManager.Core.Models;

namespace CatManager.Breeding.Genetics;

/// <summary>One line of descent from each cat up to a common ancestor; the two lines meet only at that ancestor.</summary>
/// <param name="FromA">Cat A first, the common ancestor last (just the ancestor when A is the ancestor).</param>
/// <param name="FromB">Cat B first, the common ancestor last.</param>
public sealed record AncestorPath(IReadOnlyList<CatId> FromA, IReadOnlyList<CatId> FromB)
{
    /// <summary>Steps (parent links) on both sides together.</summary>
    public int Steps => FromA.Count - 1 + FromB.Count - 1;
}

/// <summary>A shared ancestor of two cats and its part of their kinship.</summary>
/// <param name="Contribution">Σ over its paths of ½^(steps + 1) · (1 + F_ancestor).</param>
public sealed record CommonAncestor(CatId Ancestor, double? AncestorInbreeding, IReadOnlyList<AncestorPath> Paths, double Contribution);

/// <summary>How two cats are related, with the shared ancestors that explain it.</summary>
public sealed record RelationshipAnalysis
{
    public required CatId A { get; init; }
    public required CatId B { get; init; }

    /// <summary>φ(A, B) by the game's recursive method.</summary>
    public required double Kinship { get; init; }

    /// <summary>COI of a kitten of A and B (= φ).</summary>
    public double OffspringInbreeding => Kinship;

    public required double? Relatedness { get; init; }
    public required InbreedingRisk Risk { get; init; }

    /// <summary>Common ancestors ordered by contribution; a cat that is an ancestor of the other appears here too.</summary>
    public required IReadOnlyList<CommonAncestor> CommonAncestors { get; init; }

    /// <summary>Sum of the path contributions; equals <see cref="Kinship"/> unless paths were cut off or data is incomplete.</summary>
    public required double PathSum { get; init; }

    /// <summary>True when there were more paths than the analysis lists (the kinship value itself is still exact).</summary>
    public required bool PathsTruncated { get; init; }

    public required PedigreeCompleteness CompletenessA { get; init; }
    public required PedigreeCompleteness CompletenessB { get; init; }
}

/// <summary>Finds common ancestors and the paths through them (Wright's path method), next to the recursive φ.</summary>
public sealed class RelationshipAnalyzer(KinshipCalculator kinship)
{
    /// <summary>Upper bound for paths listed per side, to keep dense pedigrees cheap.</summary>
    public int MaxPathsPerSide { get; init; } = 5000;

    /// <summary>Lists the shared ancestors of two cats and every pair of upward lines that meet only at that ancestor, with each line's share of φ (Wright's path method, BREEDING_FORMULAS.md §3), next to the exact recursive φ and r.</summary>
    public RelationshipAnalysis Analyze(CatId a, CatId b)
    {
        var truncated = false;
        var pathsA = UpwardPaths(a, ref truncated);
        var pathsB = UpwardPaths(b, ref truncated);
        var common = new List<CommonAncestor>();
        double sum = 0;
        if (a != b)
        {
            foreach (var anc in pathsA.Keys.Intersect(pathsB.Keys).Order())
            {
                var f = kinship.InbreedingOf(anc);
                var paths = new List<AncestorPath>();
                double contribution = 0;
                foreach (var pa in pathsA[anc])
                {
                    var setA = pa.ToHashSet();
                    foreach (var pb in pathsB[anc])
                    {
                        // The two lines may share only the ancestor itself.
                        if (pb.Take(pb.Count - 1).Any(setA.Contains))
                        {
                            continue;
                        }

                        var path = new AncestorPath(pa, pb);
                        paths.Add(path);
                        contribution += Math.Pow(0.5, path.Steps + 1) * (1 + (f ?? 0));
                    }
                }

                if (paths.Count > 0)
                {
                    common.Add(new CommonAncestor(anc, f, paths, contribution));
                    sum += contribution;
                }
            }
        }

        var phi = kinship.Kinship(a, b);
        return new RelationshipAnalysis
        {
            A = a,
            B = b,
            Kinship = phi,
            Relatedness = kinship.Relatedness(a, b),
            Risk = InbreedingRiskScale.Of(phi),
            CommonAncestors = common.OrderByDescending(c => c.Contribution).ThenBy(c => c.Ancestor).ToList(),
            PathSum = sum,
            PathsTruncated = truncated,
            CompletenessA = PedigreeCompleteness.Of(kinship, a),
            CompletenessB = PedigreeCompleteness.Of(kinship, b),
        };
    }

    /// <summary>Every line from <paramref name="start"/> up to each ancestor (start itself included, as a 1-long line).</summary>
    private Dictionary<CatId, List<List<CatId>>> UpwardPaths(CatId start, ref bool truncated)
    {
        var result = new Dictionary<CatId, List<List<CatId>>>();
        var stack = new Stack<List<CatId>>();
        stack.Push([start]);
        var count = 0;
        while (stack.Count > 0)
        {
            var path = stack.Pop();
            var top = path[^1];
            if (!result.TryGetValue(top, out var list))
            {
                result[top] = list = [];
            }

            list.Add(path);
            if (++count >= MaxPathsPerSide)
            {
                truncated = true;
                break;
            }

            var (pa, pb) = kinship.ParentsOf(top);
            foreach (var p in new[] { pa, pb }.OfType<CatId>().Distinct())
            {
                if (!path.Contains(p))
                {
                    stack.Push([.. path, p]);
                }
            }
        }

        return result;
    }
}

/// <summary>How much of a cat's ancestry is recorded.</summary>
/// <param name="Depth">Longest recorded line in generations.</param>
/// <param name="CompleteDepth">Generations in which every ancestor is known (or the line ended at a recorded founder).</param>
/// <param name="UnknownLines">Lines that end at a cat without a pedigree entry: there the record stops, not the family.</param>
/// <param name="FounderLines">Lines that end at a recorded founder or stray (parents -1 in the save).</param>
public sealed record PedigreeCompleteness(bool HasEntry, int Depth, int CompleteDepth, int FounderLines, int UnknownLines)
{
    /// <summary>
    /// Complete: every line reaches a recorded founder, so the COI is exact relative to the founders.
    /// Partial: some line stops at a cat with no record, whose own ancestry (and inbreeding) counts as unrelated.
    /// Unknown: the cat itself has no pedigree entry.
    /// </summary>
    public PedigreeConfidence Confidence =>
        !HasEntry ? PedigreeConfidence.Unknown : UnknownLines == 0 ? PedigreeConfidence.Complete : PedigreeConfidence.Partial;

    /// <summary>Walks up a cat's recorded ancestry and counts how deep it goes and where its lines end (BREEDING_FORMULAS.md §6).</summary>
    public static PedigreeCompleteness Of(KinshipCalculator kinship, CatId id)
    {
        ArgumentNullException.ThrowIfNull(kinship);
        if (!kinship.HasEntry(id))
        {
            return new PedigreeCompleteness(false, 0, 0, 0, 0);
        }

        // Breadth-first by generation over ancestor slots (an ancestor reached twice counts on both lines).
        var level = new List<CatId> { id };
        int depth = 0, complete = -1, founders = 0, unknown = 0;
        while (level.Count > 0 && depth < 64)
        {
            var next = new List<CatId>();
            var levelComplete = true;
            foreach (var c in level)
            {
                if (!kinship.HasEntry(c))
                {
                    unknown++;
                    levelComplete = false;
                    continue;
                }

                var (a, b) = kinship.ParentsOf(c);
                if (a is null && b is null)
                {
                    founders++;
                    continue;
                }

                foreach (var p in new[] { a, b })
                {
                    if (p is { } parent)
                    {
                        next.Add(parent);
                    }
                    else
                    {
                        levelComplete = false; // one parent recorded, the other not
                        unknown++;
                    }
                }
            }

            if (levelComplete && complete == depth - 1)
            {
                complete = depth;
            }

            if (next.Count == 0)
            {
                break;
            }

            depth++;
            level = next;
            if (level.Count > 100_000)
            {
                break;
            }
        }

        return new PedigreeCompleteness(true, depth, Math.Max(complete, 0), founders, unknown);
    }
}

public enum PedigreeConfidence
{
    Unknown,
    Partial,
    Complete,
}

/// <summary>
/// The descriptive inbreeding scale of the project specification. It is not a game mechanic: the game's own labels
/// are in <c>Descriptors.Inbreeding</c>, and its birth-defect odds are a separate formula (Phase 5).
/// </summary>
public enum InbreedingRisk
{
    None,
    Low,
    Moderate,
    High,
    VeryHigh,
    Extreme,
}

public static class InbreedingRiskScale
{
    /// <summary>The descriptive inbreeding band for a COI given as a fraction (BREEDING_FORMULAS.md §5; not a game mechanic).</summary>
    public static InbreedingRisk Of(double coi) => coi switch
    {
        <= 0 => InbreedingRisk.None,
        < 0.10 => InbreedingRisk.Low,
        < 0.25 => InbreedingRisk.Moderate,
        < 0.50 => InbreedingRisk.High,
        <= 0.80 => InbreedingRisk.VeryHigh,
        _ => InbreedingRisk.Extreme,
    };

    /// <summary>Display text of an inbreeding band.</summary>
    public static string Label(InbreedingRisk r) => r switch
    {
        InbreedingRisk.None => "No known inbreeding",
        InbreedingRisk.Low => "Low",
        InbreedingRisk.Moderate => "Moderate",
        InbreedingRisk.High => "High",
        InbreedingRisk.VeryHigh => "Very high",
        _ => "Extreme",
    };
}
