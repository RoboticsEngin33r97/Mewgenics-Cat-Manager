using System.Globalization;
using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.Skia;

/// <summary>One base stat of two parents and what a kitten gets. The chances are "–" when the parents are equal.</summary>
public sealed record KittenStat(string Name, int A, int B, string ChanceA, string ChanceB, string Expected, string AtLeast);

/// <summary>What the phone's breeding page says about a kitten of two cats.</summary>
/// <param name="Warning">Why the game would not breed these two; null when it could.</param>
public sealed record KittenSheet(string? Warning, IReadOnlyList<KittenStat> Stats, string Total, IReadOnlyList<SheetSection> Sections);

/// <summary>
/// The phone's Breeding Planner. All figures come from the desktop's engine (<see cref="InheritanceCalculator"/>,
/// <see cref="KinshipCalculator"/>, <see cref="RoomCalculator"/>); this only puts them into words for a small screen.
/// </summary>
public sealed class PairPlanner
{
    private readonly ColonyModel _colony;
    private readonly KinshipCalculator _kinship;
    private readonly HouseRooms? _house;
    private readonly IReadOnlyList<HeritablePassive>? _pool;

    public PairPlanner(ColonyModel colony)
    {
        ArgumentNullException.ThrowIfNull(colony);
        _colony = colony;
        _kinship = new KinshipCalculator(colony.Snapshot.Pedigree);
        _pool = ParentGenetics.InbreedingDisorderPool(colony.Catalog);

        // Without the game's files the furniture's effects are unknown, which must not look like Stimulation 0.
        _house = colony.Catalog.IsAvailable ? RoomCalculator.Compute(colony.Snapshot, colony.Catalog) : null;
    }

    public KinshipCalculator Kinship => _kinship;

    /// <summary>Rooms whose Stimulation can be worked out from the save; empty without the game's files.</summary>
    public IReadOnlyList<RoomStats> Rooms => _house?.Rooms ?? [];

    /// <summary>The room both cats are in, where the game would breed them; null when they are apart.</summary>
    public RoomStats? SharedRoom(CatId a, CatId b) => Rooms.FirstOrDefault(r => r.Cats.Contains(a) && r.Cats.Contains(b));

    /// <summary>Two cats of the same sex have no kittens; "?" cats pair with anyone (same rule as Pair Ranking).</summary>
    public static bool SexesMatch(CatOverview a, CatOverview b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Record.Sex != b.Record.Sex || a.Record.Sex == Sex.Neutral;
    }

    /// <summary>Cats to choose from as the mate of <paramref name="mate"/> (null: not chosen yet).</summary>
    /// <param name="onlyPossible">Only cats at home or on an adventure, and of a sex that matches.</param>
    public IReadOnlyList<CatOverview> Candidates(CatOverview? mate, string? search, bool onlyPossible) =>
        [.. CatList.Arrange(_colony, search, onlyPossible ? CatListShow.Living : CatListShow.All, CatListSort.Name)
            .Where(c => c.Id != mate?.Id && (!onlyPossible || mate is null || SexesMatch(c, mate)))];

    /// <summary>"Inbreeding 12.5 % – Moderate", for a kitten of these two.</summary>
    public string InbreedingText(CatId a, CatId b)
    {
        var f = _kinship.Kinship(a, b);
        return $"Inbreeding {Chance(f)} – {InbreedingRiskScale.Label(InbreedingRiskScale.Of(f))}";
    }

    public static string RoomText(RoomStats room)
    {
        ArgumentNullException.ThrowIfNull(room);
        return $"{room.DisplayName}: Stimulation {Text(room.Stimulation)}{(room.IsComplete ? "" : " (incomplete)")}, {Text(room.Cats.Count)} {(room.Cats.Count == 1 ? "cat" : "cats")}";
    }

    public BreedingPrediction Predict(CatOverview a, CatOverview b, int stimulation)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return InheritanceCalculator.Predict(ParentGenetics.From(a.Record, _colony.Catalog), ParentGenetics.From(b.Record, _colony.Catalog),
            new BreedingConditions(stimulation, _kinship.Kinship(a.Id, b.Id), _pool));
    }

    /// <summary>The best pairs of living cats that can pair, by the desktop's Pair Ranking.</summary>
    /// <param name="fallback">Stimulation for cats that are in different rooms; null leaves those pairs out.</param>
    public PairRankingResult Rank(IReadOnlyList<PairObjective> objectives, int? fallback, int keep, IProgress<double>? progress = null, CancellationToken ct = default) =>
        PairRanker.Rank(_colony, _kinship, _house, objectives, new PairRankingOptions(FallbackStimulation: fallback, Keep: keep), progress, ct);

    /// <summary>The figures of a ranked pair, in one line.</summary>
    public static string Facts(RankedPair pair)
    {
        ArgumentNullException.ThrowIfNull(pair);
        var p = pair.Prediction;
        return string.Create(CultureInfo.InvariantCulture, $"Stats {p.ExpectedTotal:0.0} · inbreeding {Chance(p.Conditions.Inbreeding)} · disorder {Chance(p.AnyDisorderChance)}");
    }

    /// <summary>Why a pair has its score: a line for each objective that counts, the one that gave most first.</summary>
    public static string Why(RankedPair pair)
    {
        ArgumentNullException.ThrowIfNull(pair);
        var all = pair.Results.Where(r => r.Objective.Weight > 0).ToList();
        var sum = all.Sum(r => r.Objective.Weight);
        return string.Join("\n", all.OrderByDescending(r => r.Objective.Weight * r.Normalised).Select(r => string.Create(CultureInfo.InvariantCulture,
            $"{r.Objective.Title}: {r.RawText}. Gives {100 * r.Objective.Weight * r.Normalised / sum:0.0} of {100 * r.Objective.Weight / sum:0.0} points.")))
            + $"\n\nStimulation {Text(pair.Stimulation)} ({(pair.StimulationSource == "entered" ? "entered by you" : pair.StimulationSource)}).";
    }

    /// <summary>How many pairs were looked at, and which were left out.</summary>
    public static string Summary(PairRankingResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var text = result.Evaluated == 0 ? "No pair could be ranked."
            : $"{Text(result.Evaluated)} {(result.Evaluated == 1 ? "pair" : "pairs")} compared{(result.Pairs.Count < result.Evaluated ? $", the best {Text(result.Pairs.Count)} shown" : "")}. Points only compare these pairs with each other, under your weights.";
        return result.SkippedNoStimulation == 0 ? text
            : $"{text} {Text(result.SkippedNoStimulation)} pairs in different rooms are left out: enter a Stimulation to include them.";
    }

    /// <param name="room">The room the Stimulation comes from; null when the user entered it.</param>
    /// <param name="target">The stat value to show the chance of reaching.</param>
    public KittenSheet Of(CatOverview a, CatOverview b, int stimulation, RoomStats? room, int target)
    {
        var p = Predict(a, b, stimulation);
        var catalog = _colony.Catalog;
        string From(Origin o) => o switch
        {
            Origin.ParentA => "from " + a.Name,
            Origin.ParentB => "from " + b.Name,
            Origin.Both => "from both",
            _ => "random",
        };
        SheetLine Ability(TraitChance t) => new($"{t.Name}: {Chance(t.Chance)}", Join(From(t.Origin), t.Note), null, SheetIcon.Ability(catalog, t.Id));
        SheetLine Passive(TraitChance t, string detail, bool bad) => new($"{t.Name}: {Chance(t.Chance)}", detail, null, SheetIcon.Passive(catalog, t.Id, 1), bad);

        var f = p.Conditions.Inbreeding;
        var facts = new List<SheetLine>
        {
            new("Inbreeding", $"{Chance(f)} – {InbreedingRiskScale.Label(InbreedingRiskScale.Of(f))}\nVERIFIED"),
            new("Recorded ancestry", $"{a.Name}: {Pedigree(a.Id)}\n{b.Name}: {Pedigree(b.Id)}"),
            new("Stimulation", room is null ? $"{Text(stimulation)}, as entered" : $"{Text(stimulation)}, from the furniture in {room.DisplayName}{(room.IsComplete ? "" : "; some pieces are unknown and not counted")}\nESTIMATED"),
            new("Any disorder", Chance(p.AnyDisorderChance) + "\nDOCUMENTED"),
            new("New birth defect", Chance(p.NewBirthDefectChance) + "\nDOCUMENTED"),
            new("Mutated part groups", string.Create(CultureInfo.InvariantCulture, $"{p.ExpectedMutatedGroups:0.00} of 10 expected, at most {p.MaxMutatedGroups}\nDOCUMENTED")),
            new("Twins", (p.TwinChance is { } tw ? Chance(tw) : "unknown") + "\nDOCUMENTED"),
        };

        // Some twenty disorders can only come from inbreeding, each with a small chance: they share a line.
        var disorders = p.Disorders.Where(t => t.Origin != Origin.Random).Select(t => Passive(t, Join(From(t.Origin), t.Note.Length > 0 ? "or from inbreeding" : ""), true)).ToList();
        var random = p.Disorders.Where(t => t.Origin == Origin.Random).GroupBy(t => Chance(t.Chance)).Select(g => $"{g.Key}{(g.Count() == 1 ? "" : " each")}: {string.Join(", ", g.Select(t => t.Name))}");
        disorders.Add(new($"From inbreeding, any: {Chance(p.InbreedingDisorderChance)}",
            _pool is null ? "Which one is unknown without the game's files" : $"One of the game's {Text(_pool.Count)} birth-defect disorders", string.Join("\n", random), Bad: true));

        var sections = new List<SheetSection>
        {
            new("The kitten", facts),
            new($"Abilities (any: {Chance(p.AnyActiveChance)})", [.. p.Actives.Select(Ability)]),
            new($"Passives (any: {Chance(p.AnyPassiveChance)})", [.. p.Passives.Select(t => Passive(t, Join(From(t.Origin), t.Note), false))]),
            new($"Disorders (any: {Chance(p.AnyDisorderChance)})", disorders),
            new("Body parts", [.. p.Parts.Select(x => Part(x, a.Name, b.Name))]),
            new("Shared ancestors", Shared(a.Id, b.Id)),
            new("About the figures",
            [
                .. p.Notes.Select(n => new SheetLine(n)),
                new("Each stat comes from one parent; nothing is averaged. TESTED on kittens of a real save."),
                new("The other rules are DOCUMENTED: Breeding page of mewgenics.wiki.gg, game 1.1.21039. Where a new birth defect lands, and what a rerolled part becomes, are ESTIMATED."),
            ]),
        };

        var warnings = new List<string>();
        if (!SexesMatch(a, b))
        {
            warnings.Add("Two cats of the same sex have no kittens in the game. The figures show what a kitten would inherit if they could.");
        }

        if (new[] { a, b }.Where(c => !CatList.IsHere(c)).Select(c => c.Name).ToList() is { Count: > 0 } gone)
        {
            warnings.Add($"{string.Join(" and ", gone)} {(gone.Count == 1 ? "is" : "are")} no longer in the colony.");
        }

        if (room is { BreedingSuppressed: true })
        {
            warnings.Add($"{room.DisplayName} has furniture that stops breeding.");
        }

        var all = p.Stats.Aggregate(1.0, (sum, s) => sum * s.ChanceAtLeast(target));
        return new KittenSheet(warnings.Count == 0 ? null : string.Join(" ", warnings),
            [.. p.Stats.Select(s => new KittenStat(Formatting.StatShort(s.Stat), s.FromA, s.FromB, s.FromA == s.FromB ? "–" : Chance(s.ChanceFromA), s.FromA == s.FromB ? "–" : Chance(s.ChanceFromB),
                s.Expected.ToString("0.0#", CultureInfo.InvariantCulture), Chance(s.ChanceAtLeast(target))))],
            string.Create(CultureInfo.InvariantCulture, $"Total {p.TotalBaseStats.Keys.Min()}–{p.TotalBaseStats.Keys.Max()}, expected {p.ExpectedTotal:0.0}. Every stat at least {target}: {Chance(all)}."),
            [.. sections.Where(x => x.Lines.Count > 0)]);
    }

    private static SheetLine Part(PartPrediction part, string a, string b)
    {
        static string Version(PartVersion v) => v.Kind switch
        {
            PartKind.Ordinary => "ordinary",
            PartKind.Mutation => v.Label,
            PartKind.BirthDefect => v.Label + " (defect)",
            _ => v.Label + " (?)",
        };
        var outcomes = string.Join(" · ", part.Outcomes.Where(o => o.Chance >= 0.0005).OrderByDescending(o => o.Chance).Select(o => $"{o.Label} {Chance(o.Chance)}"));
        return new(part.Group == PartGroup.FurTexture ? "Fur texture" : part.Group.ToString(), $"{a}: {Version(part.A)} · {b}: {Version(part.B)}",
            outcomes + (part.Uncertain ? "\nThe kinds of these parts are unknown, so the split is 50/50 (UNKNOWN)." : ""));
    }

    private List<SheetLine> Shared(CatId a, CatId b)
    {
        const int most = 8;
        string Name(CatId id) => _colony.Cats.TryGetValue(id, out var c) ? c.Name : $"#{id} (no record in save)";
        var shared = new RelationshipAnalyzer(_kinship).Analyze(a, b).CommonAncestors;
        var lines = shared.Take(most).Select(x => new SheetLine(Name(x.Ancestor),
            $"adds {Chance(x.Contribution)} inbreeding, {Text(x.Paths.Count)} {(x.Paths.Count == 1 ? "path" : "paths")}")).ToList();
        if (shared.Count > most)
        {
            lines.Add(new($"and {Text(shared.Count - most)} more"));
        }

        return lines;
    }

    private string Pedigree(CatId id)
    {
        var c = PedigreeCompleteness.Of(_kinship, id);
        return c.Confidence switch
        {
            PedigreeConfidence.Unknown => "not recorded",
            PedigreeConfidence.Complete => $"complete, {Generations(c.Depth)}",
            _ => $"partial, {Generations(c.Depth)}",
        };
    }

    private static string Generations(int n) => $"{Text(n)} {(n == 1 ? "generation" : "generations")}";

    private static string Join(string a, string b) => b.Length == 0 ? a : $"{a} · {b}";

    private static string Chance(double v) => (v * 100).ToString(v is > 0 and < 0.001 ? "0.000" : "0.0", CultureInfo.InvariantCulture) + " %";

    private static string Text(int v) => v.ToString(CultureInfo.InvariantCulture);
}
