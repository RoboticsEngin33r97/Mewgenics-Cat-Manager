using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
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
}

/// <summary>Every living cat's suggestion, best breeders first, and the NPCs that take cats.</summary>
public sealed record KeepOrGiveResult(IReadOnlyList<KeepAdvice> Cats, IReadOnlyList<GiftRecipient> Recipients);

/// <summary>
/// Suggests which living cats are worth keeping for breeding and which could be given away, and to whom.
/// <para>
/// Breeding value (ESTIMATED: this app's own weighting, not game mechanics). The breeding pool is every living cat in
/// the house or on an adventure. Each part runs from 0 to 1:
/// </para>
/// <list type="bullet">
/// <item>Base stats, weight 0.40: for each of the seven inherited stats, where the cat lies between the pool's lowest
/// and highest value; the mean of the seven. Kittens inherit each stat from one parent (TESTED), so high stats are what
/// a breeder passes on.</item>
/// <item>Rare traits, weight 0.20: 1 when the cat carries a mutation (not a birth defect) no other cat in the pool has,
/// 0.5 when one other cat has it; for a passive, which a kitten inherits only by a small chance, 0.4 and 0.2; otherwise 0.</item>
/// <item>Partners, weight 0.15: the share of pool cats of a compatible sex that the cat could breed with at a kinship
/// below 1/16 (a kitten's inbreeding below 6.25 %).</item>
/// <item>Health, weight 0.15: 1 minus 0.35 per birth defect, 0.35 per disorder and twice the cat's own inbreeding
/// coefficient, at least 0. Disorders and defects can be passed on.</item>
/// <item>Time left, weight 0.10: young 1, middle-aged 0.6, old 0.2 (old cats die of old age).</item>
/// </list>
/// <para>
/// Verdict, by the cat's place in the colony sorted by breeding value: the better half keep, the next quarter consider,
/// the last quarter give away. A favourite and a cat of the two best breeding pairs are always kept, the only carrier of a mutation is never below "consider",
/// and a cat beaten on every stat by another cat, without a mutation of its own, gets that as a strong reason against.
/// </para>
/// <para>
/// Who takes which cats comes from the game's dialogue (each NPC says what it wants when it starts taking cats),
/// data/npc_favor_unlocks.gon (Tracy's age and Butch's chapter on each reward step) and the Mewgenics wiki; the save's
/// npc_progress and the cats' donation flags agree on every count in the save this was worked out on (TESTED).
/// </para>
/// </summary>
public static class KeepOrGiveAdvisor
{
    /// <summary>Share of the colony, best first, suggested to keep.</summary>
    public const double KeepShare = 0.5;

    /// <summary>Share after that suggested to consider; the rest is suggested to give away.</summary>
    public const double ConsiderShare = 0.25;

    public const double PartnerKinship = 1.0 / 16;

    private const double StatWeight = 0.40;
    private const double RareWeight = 0.20;
    private const double PartnerWeight = 0.15;
    private const double HealthWeight = 0.15;
    private const double LifeWeight = 0.10;

    private static readonly StatKind[] Stats = Enum.GetValues<StatKind>();

    /// <summary>The cats worth keeping for breeding: those with the verdict Keep.</summary>
    public static IReadOnlySet<CatId> Breeders(ColonyModel colony, KinshipCalculator? kinship, Func<CatId, bool>? isFavourite = null) =>
        Advise(colony, kinship, isFavourite).Cats.Where(a => a.Verdict == KeepVerdict.Keep).Select(a => a.Cat.Id).ToHashSet();

    /// <summary>Keep, consider or give-away verdict for every living cat, with its breeding value, the reasons and the characters who would take it (BREEDING_FORMULAS.md §22, ESTIMATED weights).</summary>
    public static KeepOrGiveResult Advise(ColonyModel colony, KinshipCalculator? kinship, Func<CatId, bool>? isFavourite = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var recipients = Recipients(colony);
        var pool = colony.Cats.Values
            .Where(c => c.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure)
            .ToList();

        var traitCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in pool.SelectMany(RareKeys))
        {
            traitCounts[key] = traitCounts.GetValueOrDefault(key) + 1;
        }

        var lo = Stats.ToDictionary(s => s, s => pool.Count == 0 ? 0 : pool.Min(c => c.Record.Stats.Heritable[s]));
        var hi = Stats.ToDictionary(s => s, s => pool.Count == 0 ? 0 : pool.Max(c => c.Record.Stats.Heritable[s]));

        var scored = pool
            .Select(c => Of(c, pool, traitCounts, lo, hi, kinship, isFavourite?.Invoke(c.Id) == true, recipients))
            .OrderByDescending(a => a.Score)
            .ThenBy(a => a.Cat.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var partners = BreedingAdvisor.BestPairs(colony, kinship).SelectMany(p => new[] { (p.A.Id, Partner: p.B), (p.B.Id, Partner: p.A) }).ToDictionary(x => x.Id, x => x.Partner);
        var advice = scored
            .Select(a => partners.TryGetValue(a.Cat.Id, out var partner)
                ? a with { BestPartner = partner, Reasons = [new PairReason(ReasonKind.Good, "Best pair", $"One of your best breeding pairs with {partner.Name}.", 1), .. a.Reasons] }
                : a)
            .Select((a, i) => a with { Verdict = VerdictAt(i, scored.Count, a) }).ToList();
        return new KeepOrGiveResult(advice, recipients);
    }

    /// <summary>
    /// The verdict from the cat's place in the colony: the better half is kept, the next quarter considered, the last
    /// quarter suggested for giving away. A favourite and a cat of the best breeding pairs are always kept; the only carrier of a mutation is never below "consider".
    /// </summary>
    public static KeepVerdict VerdictAt(int rank, int count, KeepAdvice advice)
    {
        ArgumentNullException.ThrowIfNull(advice);
        if (advice.Favourite || advice.BestPartner is not null)
        {
            return KeepVerdict.Keep;
        }

        var place = count <= 1 ? 0 : rank / (double)(count - 1);
        var verdict = place < KeepShare ? KeepVerdict.Keep : place < KeepShare + ConsiderShare ? KeepVerdict.Consider : KeepVerdict.GiveAway;
        return advice.HasUniqueMutation && verdict == KeepVerdict.GiveAway ? KeepVerdict.Consider : verdict;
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
        Dictionary<StatKind, int> lo, Dictionary<StatKind, int> hi, KinshipCalculator? kinship, bool favourite,
        IReadOnlyList<GiftRecipient> recipients)
    {
        var reasons = new List<PairReason>();
        var heritable = cat.Record.Stats.Heritable;

        // Base stats.
        var statScore = Stats.Average(s => hi[s] == lo[s] ? 0.5 : (heritable[s] - lo[s]) / (double)(hi[s] - lo[s]));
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
        var scarcePassives = rare.Where(t => !t.Mutation && t.Count == 2).Select(t => Label(t.Key, cat)).ToList();
        var rareScore = uniqueMutations.Count > 0 ? 1 : scarceMutations.Count > 0 ? 0.5 : uniquePassives.Count > 0 ? 0.4 : scarcePassives.Count > 0 ? 0.2 : 0;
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

        // Partners.
        var mates = pool.Where(o => o.Id != cat.Id && (o.Record.Sex != cat.Record.Sex || cat.Record.Sex == Sex.Neutral || o.Record.Sex == Sex.Neutral)).ToList();
        double partnerScore;
        if (mates.Count == 0)
        {
            partnerScore = 0;
            reasons.Add(new PairReason(ReasonKind.Bad, "No partners", "No living cat of a compatible sex.", 0.6));
        }
        else if (kinship is null)
        {
            partnerScore = 0.5;
        }
        else
        {
            var open = mates.Count(o => kinship.Kinship(cat.Id, o.Id) < PartnerKinship);
            partnerScore = open / (double)mates.Count;
            if (partnerScore >= 0.75)
            {
                reasons.Add(new PairReason(ReasonKind.Good, "Fresh blood",
                    $"Can breed with {open} of {mates.Count} possible partners at low inbreeding.", 0.3));
            }
            else if (partnerScore < 0.4)
            {
                reasons.Add(new PairReason(ReasonKind.Bad, "Closely related",
                    $"Closely related to most possible partners: only {open} of {mates.Count} give a kitten below 6.25 % inbreeding.", 0.4));
            }
        }

        // Health.
        var defects = cat.Mutations.Count(m => m.IsBirthDefect == true);
        var disorders = cat.Disorders.Count;
        var coi = cat.CoefficientOfInbreeding;
        var healthScore = Math.Max(0, 1 - 0.35 * defects - 0.35 * disorders - 2 * coi);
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
        var lifeScore = cat.Record.Lifestage switch { Lifestage.Young => 1, Lifestage.Midage => 0.6, _ => 0.2 };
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
            statScore *= 0.8;
        }

        if (!cat.Record.Flags.HasFlag(CatStatusBits.Retired))
        {
            reasons.Add(new PairReason(ReasonKind.Mixed, "Can adventure", "Not retired: it can still go on adventures.", 0.1));
        }

        var score = StatWeight * statScore + RareWeight * rareScore + PartnerWeight * partnerScore + HealthWeight * healthScore + LifeWeight * lifeScore;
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
        return new KeepAdvice(cat, score, KeepVerdict.Keep, ordered, gifts, bestGift, inHouse) { Favourite = favourite, HasUniqueMutation = uniqueMutations.Count > 0 };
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
