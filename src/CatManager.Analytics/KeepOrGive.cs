using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Analytics;

/// <summary>What to do with a cat: this app's suggestion, not a game rule.</summary>
public enum KeepVerdict
{
    Keep,
    Consider,
    GiveAway,
}

/// <summary>
/// An NPC that takes cats through the house pipe, and where you stand with it.
/// </summary>
/// <param name="Npc">Who it is.</param>
/// <param name="Name">The NPC's name as the game shows it.</param>
/// <param name="Wants">Which cats it takes, in words.</param>
/// <param name="Source">Where that rule comes from.</param>
/// <param name="Confidence">How sure the rule is (docs/BREEDING_FORMULAS.md labels).</param>
/// <param name="CatsSent">Cats of your colony the save marks as given to this NPC.</param>
/// <param name="Progress">The game's favor record for this NPC (files/npc_progress), or null when the save has none.</param>
/// <param name="Next">The next reward step, or null when unknown.</param>
/// <param name="TakesLivingCats">False for the Organ Grinder, who collects dead cats himself.</param>
public sealed record GiftRecipient(DepartureRecipient Npc, string Name, string Wants, string Source, FormulaConfidence Confidence,
    int CatsSent, NpcProgress? Progress, FavorStep? Next, bool TakesLivingCats)
{
    /// <summary>The NPC takes cats now: true or false from the save, null when the save does not say.</summary>
    public bool? Accepting => Progress?.AcceptingCats;

    /// <summary>Cats still needed for <see cref="Next"/>, or null when unknown.</summary>
    public int? CatsToNext => Next is null || Progress is null ? null : Math.Max(0, Next.Favor - Progress.Progress);

    /// <summary>The next reward in words, e.g. "3 more cats: Stocks a blank collar."</summary>
    public string NextText => Next is null
        ? "Next reward not known"
        : string.Create(CultureInfo.InvariantCulture, $"{CatsToNext?.ToString(CultureInfo.InvariantCulture) ?? "?"} more cat{(CatsToNext == 1 ? "" : "s")}: {Next.Reward ?? Next.Id}");
}

/// <summary>Whether one NPC would take one cat.</summary>
/// <param name="Fits">The cat meets the NPC's rule; null when the save cannot tell.</param>
/// <param name="Why">The cat's side of the rule, e.g. "2 injuries".</param>
public sealed record GiftOption(GiftRecipient Recipient, bool? Fits, string Why);

/// <summary>The suggestion for one living cat.</summary>
/// <param name="Score">Breeding value from 0 to 1 (ESTIMATED, this app's weighting; see <see cref="KeepOrGiveAdvisor"/>).</param>
/// <param name="Reasons">Why, strongest first within good and bad.</param>
/// <param name="Gifts">Every NPC that takes living cats, and whether it would take this one.</param>
/// <param name="BestGift">The NPC to send it to: one that takes it now, closest to its next reward; null when none does.</param>
/// <param name="InHouse">Only cats in the house can be sent through the pipe; a cat on an adventure has to come home first.</param>
public sealed record KeepAdvice(CatOverview Cat, double Score, KeepVerdict Verdict, IReadOnlyList<PairReason> Reasons,
    IReadOnlyList<GiftOption> Gifts, GiftOption? BestGift, bool InHouse)
{
    /// <summary>You marked the cat as a favourite: always kept.</summary>
    public bool Favourite { get; init; }

    /// <summary>The cat it makes one of the best breeding pairs with (<see cref="BreedingAdvisor.BestPairs"/>): always kept. Null for the others.</summary>
    public CatOverview? BestPartner { get; init; }

    /// <summary>The only living carrier of a mutation (not a birth defect): never below "consider".</summary>
    public bool HasUniqueMutation { get; init; }

    /// <summary>The breeding value in stat points, comparable with a cat's seven stats added up; <see cref="Score"/> is the same on a scale from 0 to 1.</summary>
    public double Points { get; init; }

    /// <summary>The seven inherited stats added up.</summary>
    public int Total { get; init; }

    /// <summary>Its litters with the cats that live here, best first. Close relatives are left out.</summary>
    public IReadOnlyList<LitterOutlook> Litters { get; init; } = [];

    /// <summary>The class it is the best of the colony at, among the goal's classes: always kept. Null for the others.</summary>
    public string? BestAt { get; init; }

    /// <summary>A stray at the door: it has no room yet and is gone the next day.</summary>
    public bool IsStray { get; init; }

    /// <summary>No stronger than a stray, in a colony that has better.</summary>
    public bool Weak { get; init; }

    /// <summary>Kept whatever its rank.</summary>
    public bool Protected => Favourite || BestPartner is not null || BestAt is not null || Carries is not null;

    /// <summary>Breeding for perfect cats: the colony's highest value of this stat would be lost without it, e.g. "LCK 7"; null for the others.</summary>
    public string? Carries { get; init; }

    /// <summary>It is the only cat with <see cref="Carries"/>.</summary>
    public bool OnlyCarrier { get; init; }

    /// <summary>A kitten that Tink takes, today only.</summary>
    public bool TinkTodayOnly => InHouse && Gifts.Any(g => g is { Fits: true, Recipient: { Npc: DepartureRecipient.Tink, Accepting: true } });
}

/// <summary>Every living cat's suggestion, best breeders first, and the NPCs that take cats.</summary>
public sealed record KeepOrGiveResult(IReadOnlyList<KeepAdvice> Cats, IReadOnlyList<GiftRecipient> Recipients)
{
    /// <summary>How many cats the suggestion keeps.</summary>
    public int Capacity { get; init; }
}

/// <summary>
/// Suggests which living cats are worth keeping for breeding and which could be given away, and to whom.
/// <para>
/// Breeding value in stat points (ESTIMATED: this app's own weighting; the odds in it are the game's). Two thirds is
/// what the cat's two best litters are worth (<see cref="LitterOutlook"/>: about the best of ten kittens, minus what the
/// risk of birth defects and disorders costs) and one third its own seven stats added up. A mutation nobody else has
/// adds 1 and one that one other cat has 0.5; a passive nobody else has adds 0.1, as a kitten seldom inherits it. Middle
/// age costs 0.5 and old age 3.
/// </para>
/// <para>
/// Verdict: the house keeps as many cats as the player says, or four to a room, since a fifth costs Comfort. Favourites, the cats of the two best
/// breeding pairs and the best cat for each class of the <see cref="BreedingGoal"/> are always kept and the other places go to the highest values. The rest are
/// given away. The only carrier of a mutation is never below "consider", and neither is a cat no stronger than a stray better than that.
/// </para>
/// <para>
/// Who takes which cats comes from the game's dialogue (each NPC says what it wants when it starts taking cats),
/// data/npc_favor_unlocks.gon (Tracy's age and Butch's chapter on each reward step) and the Mewgenics wiki; the save's
/// npc_progress and the cats' donation flags agree on every count in the save this was worked out on (TESTED).
/// </para>
/// </summary>
public static class KeepOrGiveAdvisor
{
    private const double LitterShare = 2.0 / 3;

    /// <summary>A cat with nobody to breed with is worth its own stats minus this.</summary>
    private const double NoPartnerCost = 3;
    private const int BestTotal = 49;

    private static readonly StatKind[] Stats = Enum.GetValues<StatKind>();

    /// <summary>The cats worth keeping for breeding: those with the verdict Keep.</summary>
    public static IReadOnlySet<CatId> Breeders(ColonyModel colony, KinshipCalculator? kinship, Func<CatId, bool>? isFavourite = null, int? capacity = null, BreedingGoal? goal = null) =>
        Advise(colony, kinship, isFavourite, capacity, goal).Cats.Where(a => a.Verdict == KeepVerdict.Keep).Select(a => a.Cat.Id).ToHashSet();

    /// <summary>A cat in the house without a room: a stray the player has not taken in.</summary>
    public static bool IsStray(CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Whereabouts.Status == CatStatus.InHouse && string.IsNullOrEmpty(cat.Whereabouts.Room);
    }

    /// <summary>Keep, consider or give-away verdict for every living cat, with its breeding value, the reasons and the characters who would take it (BREEDING_FORMULAS.md §22, ESTIMATED weights).</summary>
    /// <param name="capacity">How many cats to keep; null for four to a room.</param>
    /// <param name="goal">What the player breeds for; null for strong cats with a good Cleric and Tank.</param>
    public static KeepOrGiveResult Advise(ColonyModel colony, KinshipCalculator? kinship, Func<CatId, bool>? isFavourite = null, int? capacity = null, BreedingGoal? goal = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        goal ??= BreedingGoal.Default;
        kinship ??= new KinshipCalculator(colony.Snapshot.Pedigree);
        var recipients = Recipients(colony);
        var living = colony.Cats.Values.Where(c => c.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure).ToList();
        var pool = living.Where(c => !IsStray(c)).ToList();
        var rooms = RoomCalculator.Compute(colony.Snapshot, colony.Catalog).Rooms.Where(r => r.Room.Length > 0).ToList(); // a stray has no room
        var places = capacity ?? RoomCalculator.CrowdingFreeCats * Math.Max(1, rooms.Count);
        var stimulation = rooms.Count == 0 ? 0 : Math.Max(0, rooms.Max(r => r.Stimulation));

        var traitCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in living.SelectMany(RareKeys))
        {
            traitCounts[key] = traitCounts.GetValueOrDefault(key) + 1;
        }

        var lo = Stats.ToDictionary(s => s, s => living.Count == 0 ? 0 : living.Min(c => c.Record.Stats.Heritable[s]));
        var hi = Stats.ToDictionary(s => s, s => living.Count == 0 ? 0 : living.Max(c => c.Record.Stats.Heritable[s]));
        var partners = BreedingAdvisor.BestPairs(colony, kinship, goal: goal).SelectMany(p => new[] { (p.A.Id, Partner: p.B), (p.B.Id, Partner: p.A) }).ToDictionary(x => x.Id, x => x.Partner);
        var bestAt = BestAtClasses(colony, pool, goal.Classes);
        var carriers = goal.Kind == GoalKind.Perfect ? Carriers(living, hi) : [];
        var strongColony = pool.Count > 0 && pool.Max(BreedingAdvisor.Total) >= BreedingAdvisor.WeakTotal;

        var scored = living
            .Select(c => Of(c, pool, traitCounts, lo, hi, kinship, stimulation, isFavourite?.Invoke(c.Id) == true, recipients,
                partners.GetValueOrDefault(c.Id), bestAt.GetValueOrDefault(c.Id), strongColony, goal, carriers.TryGetValue(c.Id, out var carried) ? carried : null))
            .OrderByDescending(a => a.Points)
            .ThenBy(a => a.Cat.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        // The protected cats take their places first. A stray takes one only when it beats a cat that would have had it.
        var rank = scored.OrderByDescending(a => a.Protected).ThenByDescending(a => a.Points).Select((a, i) => (a.Cat.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return new KeepOrGiveResult([.. scored.Select(a => a with { Verdict = VerdictAt(rank[a.Cat.Id], places, a) })], recipients) { Capacity = places };
    }

    /// <summary>
    /// The verdict from the cat's place in line for the <paramref name="capacity"/> places: kept when there is room for it, else given away.
    /// Protected cats are always kept; the only carrier of a mutation is never below "consider", a weak cat never above it.
    /// </summary>
    public static KeepVerdict VerdictAt(int rank, int capacity, KeepAdvice advice)
    {
        ArgumentNullException.ThrowIfNull(advice);
        if (advice.Protected)
        {
            return KeepVerdict.Keep;
        }

        if (rank >= capacity)
        {
            return advice.HasUniqueMutation ? KeepVerdict.Consider : KeepVerdict.GiveAway;
        }

        return advice.Weak ? KeepVerdict.Consider : KeepVerdict.Keep;
    }

    /// <summary>
    /// The fewest cats that together have the colony's highest value of every stat, so that none is lost: a kitten never gets more
    /// than its better parent. The rarest stat first; a cat that lives here before a stray.
    /// </summary>
    private static Dictionary<CatId, (StatKind Stat, bool Only)> Carriers(List<CatOverview> living, Dictionary<StatKind, int> hi)
    {
        var chosen = new Dictionary<CatId, (StatKind, bool)>();
        var holders = Stats.Select(s => (Stat: s, Cats: living.Where(c => c.Record.Stats.Heritable[s] == hi[s]).ToList())).Where(h => h.Cats.Count > 0);
        foreach (var (stat, cats) in holders.OrderBy(h => h.Cats.Count).ThenBy(h => h.Stat))
        {
            if (!cats.Any(c => chosen.ContainsKey(c.Id)))
            {
                var cat = cats.OrderBy(IsStray).ThenBy(c => c.Record.Lifestage == Lifestage.Old)
                    .ThenByDescending(c => Stats.Count(s => c.Record.Stats.Heritable[s] == hi[s])).ThenByDescending(BreedingAdvisor.Total).ThenBy(c => c.Id).First();
                chosen[cat.Id] = (stat, cats.Count == 1);
            }
        }

        return chosen;
    }

    /// <summary>The best cat for each of the wanted classes, by the class score of <see cref="ClassAdvisor.RankCats"/>; each cat once.</summary>
    private static Dictionary<CatId, string> BestAtClasses(ColonyModel colony, List<CatOverview> pool, IReadOnlyList<string> classes)
    {
        var best = new Dictionary<CatId, string>();
        foreach (var id in classes)
        {
            if (colony.Catalog.Classes.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } info
                && ClassAdvisor.RankCats(pool.Where(c => !best.ContainsKey(c.Id) && CanBe(c, info.Id)), ClassProfile.FromGameData(info)) is [var top, ..])
            {
                best[top.Cat.Id] = info.Name;
            }
        }

        return best;

        // It has the class already, or is still free to take one.
        static bool CanBe(CatOverview cat, string id) => id.Equals(cat.Record.Collar, StringComparison.OrdinalIgnoreCase)
            || (ClassAdvisor.IsCollarless(cat.Record.Collar) && !cat.Record.Flags.HasFlag(CatStatusBits.Retired));
    }

    /// <summary>The NPCs that take cats, with the save's progress for each.</summary>
    public static IReadOnlyList<GiftRecipient> Recipients(ColonyModel colony)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var tables = colony.Catalog.FavorTables;
        var sent = colony.Cats.Values.Where(c => c.Whereabouts.DepartedTo is not null)
            .GroupBy(c => c.Whereabouts.DepartedTo!.Value).ToDictionary(g => g.Key, g => g.Count());

        GiftRecipient Make(DepartureRecipient npc, string block, string name, string wants, string source, FormulaConfidence confidence, bool living = true)
        {
            var table = tables.FirstOrDefault(t => t.Npc == block);
            var progress = table is null ? null : colony.Snapshot.NpcProgress.FirstOrDefault(p => table.Steps.Any(s => s.Id == p.NextStep));
            var next = progress is null ? null : table!.Steps.FirstOrDefault(s => s.Id == progress.NextStep);
            return new GiftRecipient(npc, name, wants, source, confidence, sent.GetValueOrDefault(npc), progress, next, living);
        }

        return
        [
            Make(DepartureRecipient.Tink, "Tink", "Tink", "Kittens, 1 day old", "Tink's dialogue (\"send me your kittens\") and the Mewgenics wiki", FormulaConfidence.Documented),
            Make(DepartureRecipient.BabyJack, "Jack", "Baby Jack", "Injured cats", "Jack's dialogue (\"cats that are all broked up\") and the wiki; every cat your save gave him was injured", FormulaConfidence.Documented),
            Make(DepartureRecipient.DrBeanies, "Beanies", "Dr. Beanies", "Cats with mutations, birth defects, disorders or parasites", "Dr. Beanies' dialogue and the wiki; he stops taking cats while you hold 5 side-quest items", FormulaConfidence.Documented),
            Make(DepartureRecipient.Butch, "Butch", "Butch", "Retired cats that have reached the chapter his next reward asks for", "the wiki, and required_act / required_chapter on his steps in data/npc_favor_unlocks.gon", FormulaConfidence.Documented),
            Make(DepartureRecipient.Frank, "Frank", "Frank", "Retired cats", "the wiki; every cat your save gave him was retired", FormulaConfidence.Documented),
            Make(DepartureRecipient.Tracy, "Tracy", "Tracy", "Cats 5 days old or older", "Tracy's dialogue (\"a cat age 5 or older\") and required_age on her steps in data/npc_favor_unlocks.gon", FormulaConfidence.Documented),
            Make(DepartureRecipient.OrganGrinder, "OrganGrinder", "Organ Grinder", "Dead cats; he collects them from lost runs himself", "the wiki", FormulaConfidence.Documented, living: false),
        ];
    }

    /// <summary>Whether <paramref name="r"/> would take <paramref name="cat"/>.</summary>
    public static GiftOption Fit(GiftRecipient r, CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(cat);
        var rec = cat.Record;
        var retired = rec.Flags.HasFlag(CatStatusBits.Retired);
        switch (r.Npc)
        {
            case DepartureRecipient.Tink:
                return cat.AgeDays is { } a
                    ? new GiftOption(r, a <= 1, a <= 1 ? "A kitten" : $"{Days(a)} old, not a kitten")
                    : new GiftOption(r, null, "Age unknown");
            case DepartureRecipient.Tracy:
                var need = r.Next?.RequiredAge ?? 5;
                return cat.AgeDays is { } age
                    ? new GiftOption(r, age >= need, age >= need ? $"{Days(age)} old" : $"{Days(age)} old, needs {Days(need)}")
                    : new GiftOption(r, null, "Age unknown");
            case DepartureRecipient.BabyJack:
                var injuries = rec.Injuries.Total;
                return new GiftOption(r, injuries > 0, injuries > 0 ? Count(injuries, "injury", "injuries") : "Not injured");
            case DepartureRecipient.DrBeanies:
                var mutations = cat.Mutations.Count(m => m.IsBirthDefect != true);
                var defects = cat.Mutations.Count(m => m.IsBirthDefect == true);
                var disorders = cat.Disorders.Count;
                var parts = new List<string>();
                if (mutations > 0)
                {
                    parts.Add(Count(mutations, "mutation", "mutations"));
                }

                if (defects > 0)
                {
                    parts.Add(Count(defects, "birth defect", "birth defects"));
                }

                if (disorders > 0)
                {
                    parts.Add(Count(disorders, "disorder", "disorders"));
                }

                return parts.Count > 0
                    ? new GiftOption(r, true, string.Join(", ", parts))
                    : new GiftOption(r, false, "No mutation, birth defect or disorder (parasites are not read from the save)");
            case DepartureRecipient.Frank:
                return new GiftOption(r, retired, retired ? "Retired" : "Not retired");
            case DepartureRecipient.Butch:
                if (!retired)
                {
                    return new GiftOption(r, false, "Not retired");
                }

                var reached = string.Create(CultureInfo.InvariantCulture, $"act {rec.Progress.CompletedAct}, chapter {rec.Progress.CompletedChapter}");
                if (r.Next is not { RequiredAct: { } act } next)
                {
                    return new GiftOption(r, true, $"Retired, reached {reached}");
                }

                var chapter = next.RequiredChapter ?? 0;
                var ok = rec.Progress.CompletedAct > act || (rec.Progress.CompletedAct == act && rec.Progress.CompletedChapter >= chapter);
                return new GiftOption(r, ok, ok
                    ? $"Retired, reached {reached}"
                    : string.Create(CultureInfo.InvariantCulture, $"Reached {reached}; his next reward needs act {act}, chapter {chapter}"));
            default:
                return new GiftOption(r, false, "Takes dead cats only");
        }
    }

    private static KeepAdvice Of(CatOverview cat, List<CatOverview> pool, Dictionary<string, int> traitCounts,
        Dictionary<StatKind, int> lo, Dictionary<StatKind, int> hi, KinshipCalculator kinship, int stimulation, bool favourite,
        IReadOnlyList<GiftRecipient> recipients, CatOverview? partner, string? bestAt, bool strongColony,
        BreedingGoal goal, (StatKind Stat, bool Only)? carried)
    {
        var reasons = new List<PairReason>();
        var heritable = cat.Record.Stats.Heritable;

        var total = BreedingAdvisor.Total(cat);
        if (partner is not null)
        {
            reasons.Add(new PairReason(ReasonKind.Good, "Best pair", $"One of your best breeding pairs with {partner.Name}.", 1));
        }

        if (bestAt is not null)
        {
            reasons.Add(new PairReason(ReasonKind.Good, $"Best {bestAt}", $"Your best cat for the {bestAt} class, by its stats.", 0.95));
        }

        if (carried is { } carry)
        {
            reasons.Add(new PairReason(ReasonKind.Good, $"Carries {Short(carry.Stat)} {heritable[carry.Stat]}", (carry.Only ? "The only cat" : "Kept as a cat")
                + $" with {Short(carry.Stat)} {heritable[carry.Stat]}, your highest: a kitten never gets more than its better parent.", 0.97));
        }

        // Litters.
        var mates = pool.Where(o => LitterOutlook.CanPair(cat, o)).ToList();
        var litters = mates.Select(o => LitterOutlook.Of(cat, o, kinship.Kinship(cat.Id, o.Id), stimulation, goal))
            .Where(l => !l.TooClose).OrderByDescending(l => l.Value).ThenBy(l => l.PartnerOf(cat.Id).Id).ToList();
        if (litters is [var first, ..])
        {
            reasons.Add(new PairReason(first.Best > total ? ReasonKind.Good : ReasonKind.Mixed, $"Kittens up to {first.Best}",
                string.Create(CultureInfo.InvariantCulture, $"With {first.PartnerOf(cat.Id).Name} a kitten's stats add up to about {first.Expected:0.#}, {first.Best} at best.{GoalNote(first, goal)} {Risk(first)}"), 0.7));
        }
        else
        {
            reasons.Add(mates.Count == 0
                ? new PairReason(ReasonKind.Bad, "No partners", "No cat here that it can have kittens with.", 0.6)
                : new PairReason(ReasonKind.Bad, "Closely related", "Closely related to every possible partner.", 0.6));
        }

        // Stats that stand out.
        // A stat only stands out when few cats share the value: at most a quarter of the pool (at least one).
        var few = Math.Max(1, pool.Count / 4);
        var best = Stats.Where(s => hi[s] > lo[s] && heritable[s] == hi[s] && pool.Count(o => o.Record.Stats.Heritable[s] == hi[s]) <= few).ToList();
        var worst = Stats.Where(s => hi[s] > lo[s] && heritable[s] == lo[s] && pool.Count(o => o.Record.Stats.Heritable[s] == lo[s]) <= few).ToList();
        if (best.Count > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Good, "Top stats",
                $"One of the few with the colony's highest {Join(best.Select(s => $"{Short(s)} {heritable[s]}"))}: kittens inherit each stat from one parent.",
                0.3 + 0.1 * best.Count));
        }

        if (worst.Count > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Low stats",
                $"One of the few with the colony's lowest {Join(worst.Select(s => $"{Short(s)} {heritable[s]}"))}.", 0.2 + 0.1 * worst.Count));
        }

        // Rare traits.
        // Mutations pass on per body part; a passive only with a small chance (docs/BREEDING_FORMULAS.md §9), so it weighs less.
        var rare = RareKeys(cat).Select(k => (Key: k, Count: traitCounts.GetValueOrDefault(k), Mutation: k.StartsWith("m:", StringComparison.Ordinal))).ToList();
        var uniqueMutations = rare.Where(t => t.Mutation && t.Count == 1).Select(t => Label(t.Key, cat)).ToList();
        var scarceMutations = rare.Where(t => t.Mutation && t.Count == 2).Select(t => Label(t.Key, cat)).ToList();
        var uniquePassives = rare.Where(t => !t.Mutation && t.Count == 1).Select(t => Label(t.Key, cat)).ToList();
        var rarePoints = uniqueMutations.Count > 0 ? 1 : scarceMutations.Count > 0 ? 0.5 : uniquePassives.Count > 0 ? 0.1 : 0;
        if (uniqueMutations.Count > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Good, "Only carrier", $"The only living cat with {Join(uniqueMutations)}.", 0.8));
        }
        else if (scarceMutations.Count > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Good, "Rare mutation", $"One of two living cats with {Join(scarceMutations)}.", 0.45));
        }

        if (uniquePassives.Count > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Good, "Rare passive",
                $"The only living cat with {Join(uniquePassives)}; a kitten inherits a passive only now and then.", 0.3));
        }

        // Health.
        var defects = cat.Mutations.Count(m => m.IsBirthDefect == true);
        var disorders = cat.Disorders.Count;
        var coi = cat.CoefficientOfInbreeding;
        if (defects > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Birth defects", $"{Count(defects, "birth defect", "birth defects")}.", 0.3 + 0.15 * defects));
        }

        if (disorders > 0)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Disorders", $"{Count(disorders, "disorder", "disorders")}, which kittens can inherit.", 0.3 + 0.15 * disorders));
        }

        if (coi >= 0.125)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Inbred", string.Create(CultureInfo.InvariantCulture, $"Inbreeding coefficient {coi:P0}."), Math.Min(0.8, 0.3 + coi)));
        }

        // Time left.
        var ageCost = cat.Record.Lifestage switch { Lifestage.Old => 3, Lifestage.Midage => 0.5, _ => 0 };
        if (cat.Record.Lifestage == Lifestage.Old)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Old", "Old: it can die of old age any night.", 0.5));
        }
        else if (cat.Record.Lifestage == Lifestage.Midage)
        {
            reasons.Add(new PairReason(ReasonKind.Mixed, "Middle-aged", "Middle-aged: fewer nights left to breed.", 0.2));
        }

        // Beaten on every stat by another cat, with nothing rare of its own.
        if (uniqueMutations.Count == 0 && pool.FirstOrDefault(o => o.Id != cat.Id && Dominates(o.Record.Stats.Heritable, heritable)) is { } better)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Outclassed", $"{better.Name} has every stat at least as high.", 0.6));
        }

        if (!cat.Record.Flags.HasFlag(CatStatusBits.Retired))
        {
            reasons.Add(new PairReason(ReasonKind.Mixed, "Can adventure", "Not retired: it can still go on adventures.", 0.1));
        }

        var weak = strongColony && total <= BreedingAdvisor.StrayTotal;
        if (weak)
        {
            reasons.Add(new PairReason(ReasonKind.Bad, "Weak", string.Create(CultureInfo.InvariantCulture, $"Its stats add up to {total}, no more than a stray's."), 0.55));
        }

        var litter = litters.Count > 0 ? litters.Take(2).Average(l => l.Value) : goal.ValueOf(cat) - NoPartnerCost;
        var points = LitterShare * litter + (1 - LitterShare) * goal.ValueOf(cat) + rarePoints - ageCost;
        if (favourite)
        {
            reasons.Add(new PairReason(ReasonKind.Good, "Favourite", "You marked it as a favourite.", 1));
        }

        var inHouse = cat.Whereabouts.Status == CatStatus.InHouse;
        var gifts = recipients.Where(r => r.TakesLivingCats).Select(r => Fit(r, cat)).ToList();
        var bestGift = inHouse
            ? gifts.Where(g => g.Fits == true && g.Recipient.Accepting == true)
                .OrderBy(g => g.Recipient.CatsToNext ?? int.MaxValue).FirstOrDefault()
            : null;

        var ordered = reasons.OrderBy(r => r.Kind).ThenByDescending(r => r.Strength).ToList();
        return new KeepAdvice(cat, Math.Clamp(points / BestTotal, 0, 1), KeepVerdict.Keep, ordered, gifts, bestGift, inHouse)
        {
            Favourite = favourite,
            HasUniqueMutation = uniqueMutations.Count > 0,
            BestPartner = partner,
            BestAt = bestAt,
            Carries = carried is { } c ? $"{Short(c.Stat)} {heritable[c.Stat]}" : null,
            OnlyCarrier = carried is { Only: true },
            Points = points,
            Total = total,
            Litters = litters,
            IsStray = IsStray(cat),
            Weak = weak,
        };
    }

    /// <summary>What the litter brings for the goal, e.g. " Good for a Tank." or " 5 of 7 stats can be 7, all of them in about 6% of kittens."; empty for strong cats.</summary>
    public static string GoalNote(LitterOutlook litter, BreedingGoal goal)
    {
        ArgumentNullException.ThrowIfNull(litter);
        ArgumentNullException.ThrowIfNull(goal);
        return goal.Kind switch
        {
            GoalKind.Classes when litter.ForClass is { } name => $" Best suited as {name}.",
            GoalKind.Perfect when litter.Sevens > 0 => string.Create(CultureInfo.InvariantCulture,
                $" {litter.Sevens} of 7 stats can be 7, all of them in about {(litter.SevensChance < 0.01 ? "1% or fewer" : $"{100 * litter.SevensChance:0}%")} of kittens."),
            _ => "",
        };
    }

    /// <summary>"They are not related." or how close they are and what it risks.</summary>
    public static string Risk(LitterOutlook litter)
    {
        ArgumentNullException.ThrowIfNull(litter);
        return litter.Kinship <= 0 ? "Not related."
            : litter.DefectChance <= 0 ? "Distantly related, no extra risk of birth defects."
            : string.Create(CultureInfo.InvariantCulture, $"Related: about {litter.DefectChance:P0} risk of a birth defect.").Replace(" %", "%", StringComparison.Ordinal);
    }

    private static bool Dominates(StatBlock a, StatBlock b) =>
        Stats.All(s => a[s] >= b[s]) && Stats.Any(s => a[s] > b[s]);

    /// <summary>Keys of a cat's traits worth keeping: mutations that are not birth defects, and passives.</summary>
    private static IEnumerable<string> RareKeys(CatOverview cat) =>
        cat.Mutations.Where(m => m.IsBirthDefect == false).Select(m => string.Create(CultureInfo.InvariantCulture, $"m:{m.Group}:{m.Index}"))
            .Concat(cat.Passives.Select(p => "p:" + p.Id))
            .Distinct(StringComparer.Ordinal);

    private static string Label(string key, CatOverview cat)
    {
        if (key.StartsWith("p:", StringComparison.Ordinal))
        {
            return "the passive " + key[2..];
        }

        var m = cat.Mutations.FirstOrDefault(x => string.Create(CultureInfo.InvariantCulture, $"m:{x.Group}:{x.Index}") == key);
        return m?.Info?.Label is { } l ? $"the mutation {l} ({m.Group})" : m is null ? "a mutation" : string.Create(CultureInfo.InvariantCulture, $"an unnamed {m.Group} mutation (#{m.Index})");
    }

    private static string Short(StatKind s) => s switch
    {
        StatKind.Strength => "STR",
        StatKind.Dexterity => "DEX",
        StatKind.Constitution => "CON",
        StatKind.Intelligence => "INT",
        StatKind.Speed => "SPD",
        StatKind.Charisma => "CHA",
        _ => "LCK",
    };

    private static string Join(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count <= 1 ? string.Concat(list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }

    private static string Count(int n, string one, string many) => string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? one : many)}");

    private static string Days(long n) => string.Create(CultureInfo.InvariantCulture, $"{n} day{(n == 1 ? "" : "s")}");
}
