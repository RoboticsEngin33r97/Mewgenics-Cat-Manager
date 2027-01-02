using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Rooms;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Analytics;

/// <summary>What the plan may use; the choices are the player's.</summary>
/// <param name="Classes">Ids of the unlocked classes; null for the basic ones.</param>
/// <param name="KeepBestPairsHome">Do not send the cats of the two best breeding pairs.</param>
/// <param name="CatsToKeep">How many cats to keep; null for four to a room.</param>
public sealed record DayWishes(IReadOnlySet<string>? Classes = null, DifficultyInfo? Difficulty = null, bool KeepBestPairsHome = true, int? CatsToKeep = null, bool WeighAbilities = true)
{
    /// <summary>What the player breeds for; null for strong cats with a good Cleric and Tank.</summary>
    public BreedingGoal? Goal { get; init; }
}

/// <summary>A cat with the one line the day's plan says about it.</summary>
/// <param name="Advice">The line, e.g. "Send as Tank: CON 7, STR 6."</param>
/// <param name="Keep">The reasons, litters and gifts behind it.</param>
/// <param name="Label">A short mark such as "Tink: today only" or "Best Cleric"; null for none.</param>
public sealed record CatAdvice(CatOverview Cat, string Advice, KeepAdvice Keep, string? Label);

/// <summary>A room tonight: who should be in it and what they can expect.</summary>
/// <param name="Note">The pair to hope for, and a risk when there is one.</param>
/// <param name="Risky">The note holds a warning.</param>
public sealed record RoomPlan(RoomStats Room, IReadOnlyList<CatAdvice> Cats, LitterOutlook? Best, string Note, bool Risky);

/// <summary>The most important thing to do today, in a few words and a sentence.</summary>
public sealed record DayHeadline(string Title, string Text, bool Urgent);

/// <summary>What to do today (BREEDING_FORMULAS.md §31). Advice, not a game rule.</summary>
public sealed record DayPlan(long? Day, long? Food, long? Coins, int CatsAtHome, DayHeadline Headline,
    IReadOnlyList<CatAdvice> Team, string TeamNote, IReadOnlyList<PairReason> TeamWarnings, bool TeamIsOut,
    IReadOnlyList<RoomPlan> Rooms, IReadOnlyList<CatAdvice> GiveAway, IReadOnlyList<CatAdvice> Strays, KeepOrGiveResult Keep)
{
    /// <summary>How close the cats living here are to 7 in every stat; null unless the player breeds for that.</summary>
    public PerfectProgress? Perfect { get; init; }

    /// <summary>About how many nights the food lasts for the cats at home (ESTIMATED: one food for each cat and night); null when unknown.</summary>
    public long? Nights => Food is { } f && CatsAtHome > 0 ? f / CatsAtHome : null;
}

/// <summary>
/// Puts the app's advice together as one plan for the day: who to give away, who to send, and who shares a room tonight.
/// It adds no game rule: the values are <see cref="KeepOrGiveAdvisor"/>'s, the team is <see cref="AdventureGuide"/>'s.
/// </summary>
public static class DayAdvisor
{
    public const string FoodKey = "house_food";
    public const string CoinsKey = "house_gold";

    /// <summary>A pair counts by how much better it is than the colony's best pair minus this: a few strong kittens rather than many weak ones.</summary>
    private const double LitterSpan = 5;

    /// <summary>What the weakest pair counts: still better than no pair.</summary>
    private const double AnyPair = 0.3;
    private const double CloseKinCost = 15;
    private const double StayBonus = 0.3;

    /// <summary>For each cat that shares a room with the partner the app calls its best, so that the plan and the reasons agree.</summary>
    private const double BestPairBonus = 2;
    private const int MaxCatsToShuffle = 80;
    private const int FrailHealth = 16;

    /// <summary>Teams compared for the classes the player wants, beside the best, and how many points such a team may be behind it.</summary>
    private const int TeamsToWeigh = 12;
    private const double WantedClassSlack = 1;

    public static DayPlan Plan(ColonyModel colony, KinshipCalculator? kinship = null, Func<CatId, bool>? isFavourite = null, DayWishes? wishes = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        wishes ??= new DayWishes();
        var goal = wishes.Goal ?? BreedingGoal.Default;
        kinship ??= new KinshipCalculator(colony.Snapshot.Pedigree);
        var keep = KeepOrGiveAdvisor.Advise(colony, kinship, isFavourite, wishes.CatsToKeep, goal);
        var residents = keep.Cats.Where(a => !a.IsStray).ToList();
        var give = residents.Where(a => a.InHouse && a.Verdict == KeepVerdict.GiveAway).OrderByDescending(a => a.TinkTodayOnly).ThenBy(a => a.Points).ToList();
        var away = residents.Where(a => !a.InHouse).ToList();

        var team = away.Count > 0 ? new Chosen([], "", []) : Send(colony, kinship, isFavourite, wishes, goal, keep, give);
        var members = away.Count > 0
            ? away.Select(a => new CatAdvice(a.Cat, AwayText(a, residents, goal), a, Label(a))).ToList()
            : team.Members;
        var note = away.Count == 0 ? team.Note
            : colony.Snapshot.Adventure?.TeamName is { Length: > 0 } name ? $"{name} is out. Reload the save when the team is home."
            : "Your team is out. Reload the save when it is home.";

        var staying = residents.Where(a => a.InHouse && a.Verdict != KeepVerdict.GiveAway).ToList();
        var rooms = Rooms(colony, kinship, staying, goal);
        var strays = keep.Cats.Where(a => a.IsStray).Select(a => new CatAdvice(a.Cat, StrayText(a, keep), a, "Leaves tomorrow")).ToList();
        var gifts = give.Select(a => new CatAdvice(a.Cat, GiveText(a), a, a.TinkTodayOnly ? "Tink: today only" : null)).ToList();

        var properties = colony.Snapshot.Properties;
        var food = properties.GetValueOrDefault(FoodKey)?.IntValue;
        var atHome = residents.Count(a => a.InHouse);
        var plan = new DayPlan(colony.Snapshot.CurrentDay, food, properties.GetValueOrDefault(CoinsKey)?.IntValue, atHome, new DayHeadline("", "", false),
            members, note, team.Warnings, away.Count > 0, rooms, gifts, strays, keep)
        {
            Perfect = goal.Kind == GoalKind.Perfect ? PerfectProgress.Of(residents.Select(a => a.Cat)) : null,
        };
        return plan with { Headline = Headline(plan, HouseBossSchedule.Read(colony.Snapshot)) };
    }

    private sealed record Chosen(IReadOnlyList<CatAdvice> Members, string Note, IReadOnlyList<PairReason> Warnings);

    /// <summary>The team for the next expedition. Cats to give away stay home unless the team would be short without them.</summary>
    private static Chosen Send(ColonyModel colony, KinshipCalculator kinship, Func<CatId, bool>? isFavourite, DayWishes wishes, BreedingGoal goal, KeepOrGiveResult keep, List<KeepAdvice> give)
    {
        var classes = colony.Catalog.Classes.Where(c => !ClassAdvisor.IsCollarless(c.Id) && ((wishes.Classes?.Contains(c.Id) ?? !c.Advanced) || goal.Classes.Contains(c.Id, StringComparer.OrdinalIgnoreCase)))
            .Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (classes.Count == 0)
        {
            return new Chosen([], "No classes to choose from: the game data was not found, or no class is ticked in the Team Builder.", []);
        }

        var strays = keep.Cats.Where(a => a.IsStray).Select(a => a.Cat.Id);
        var home = (wishes.KeepBestPairsHome ? BreedingAdvisor.KeepHome(colony, kinship, isFavourite, goal) : keep.Cats.Where(a => a.Favourite).Select(a => a.Cat.Id)).Concat(strays)
            .Concat(wishes.KeepBestPairsHome ? keep.Cats.Where(a => a.OnlyCarrier).Select(a => a.Cat.Id) : []).ToHashSet();
        var goers = colony.Cats.Values.Where(TeamPlanner.CanGo).Where(c => !home.Contains(c.Id)).Select(c => c.Id).ToHashSet();
        var without = goers.Except(give.Select(a => a.Cat.Id)).Count();
        if (without >= TeamPlanner.MaxTeamSize)
        {
            home.UnionWith(give.Select(a => a.Cat.Id));
        }

        var breeders = keep.Cats.Where(a => a.Verdict == KeepVerdict.Keep).Select(a => a.Cat.Id).ToHashSet();
        var options = new TeamOptions(classes, Alternatives: TeamsToWeigh, LeaveHome: home, Breeders: breeders, Abilities: TeamAbilityWeights.Default with { WeighAbilities = wishes.WeighAbilities })
        {
            Difficulty = wishes.Difficulty,
        };
        var teams = AdventureGuide.Suggest(colony, options).Teams;
        if (teams is not [var first, ..])
        {
            return new Chosen([], "No cat can go today: kittens, retired cats and your best breeding pairs stay home.", []);
        }

        // Among teams about as good as the best, the one with the most of the classes the player wants.
        var best = teams.Where(t => t.Team.Members.Count == first.Team.Members.Count && t.Team.Score + t.Team.Bonus >= first.Team.Score + first.Team.Bonus - WantedClassSlack)
            .MaxBy(t => t.Team.Members.Count(m => goal.Classes.Contains(m.Class.Id, StringComparer.OrdinalIgnoreCase))) ?? first;
        var byId = keep.Cats.ToDictionary(a => a.Cat.Id);
        var members = best.Team.Members.Select(m => new CatAdvice(m.Cat, SendText(m), byId[m.Cat.Id], Label(byId[m.Cat.Id]))).ToList();
        var note = members.Count < TeamPlanner.MaxTeamSize
            ? Inv($"Only {Cats(members.Count)} can go today. A short team is risky: wait if the food allows it.")
            : wishes.KeepBestPairsHome ? "Your best breeding pairs stay home, where they are safe." : "";
        return new Chosen(members, note, [.. best.Warnings.Where(w => w.Kind == ReasonKind.Bad)]);
    }

    private static string AwayText(KeepAdvice a, List<KeepAdvice> residents, BreedingGoal goal) =>
        a.Verdict == KeepVerdict.GiveAway ? "When it is home: the first to give away."
        : a.Litters.FirstOrDefault(l => residents.First(r => r.Cat.Id == l.PartnerOf(a.Cat.Id).Id).Verdict == KeepVerdict.Keep) is { } l
            ? Inv($"When it is home: breed with {l.PartnerOf(a.Cat.Id).Name}, {Reach(l, goal)}.")
        : "When it is home: nobody here to breed with.";

    private static string SendText(TeamMember m)
    {
        var stats = m.Profile.Weights.Where(w => w.Value > 0).OrderByDescending(w => w.Value).ThenByDescending(w => m.Candidate.Stats[w.Key].Effective).Take(2)
            .Select(w => Inv($"{ClassProfile.Abbreviation(w.Key)} {m.Candidate.Stats[w.Key].Effective}"));
        var health = 4 * m.Candidate.Stats[StatKind.Constitution].Effective;
        return $"Send as {m.Class.Name}: {string.Join(", ", stats)}." + (health <= FrailHealth ? Inv($" Only about {health} health, keep it at the back.") : "");
    }

    private static string GiveText(KeepAdvice a)
    {
        var why = a.Weak ? "weak"
            : a.Reasons.Any(r => r.Brief == "Outclassed") ? "another cat is at least as good on every stat"
            : a.Litters.Count == 0 ? "nobody here to breed with"
            : "its kittens would be weaker than the others'";
        return a.BestGift is { } gift
            ? $"Give to {gift.Recipient.Name}: {why}."
            : $"Nobody takes it now. Do not breed it: {why}.";
    }

    private static string StrayText(KeepAdvice a, KeepOrGiveResult keep)
    {
        if (a.Carries is { } carries)
        {
            return $"Take it in: it brings {carries}, which nobody here has.";
        }

        if (a.Verdict == KeepVerdict.Keep)
        {
            return a.Litters is [var l, ..] ? Inv($"Take it in: with {l.PartnerOf(a.Cat.Id).Name} a kitten can reach {l.Best}.") : "Take it in: it is stronger than some of your cats.";
        }

        return keep.Cats.Count(c => !c.IsStray) < keep.Capacity
            ? "You have room, but it is no stronger than an ordinary stray."
            : "Let it go: your own cats are better.";
    }

    private static string? Label(KeepAdvice a) => a.BestAt is { } c ? $"Best {c}" : a.Carries is { } s ? (a.OnlyCarrier ? "Only " : "Carries ") + s : a.Favourite ? "Favourite" : null;

    /// <summary>
    /// Shares the cats out over the rooms, at most four to a room while there are places, so that as many as possible can have strong
    /// kittens and close relatives of different sexes are kept apart. The game picks the partners at random in each room, so every
    /// possible pair in a room counts, not just the best one.
    /// </summary>
    private static List<RoomPlan> Rooms(ColonyModel colony, KinshipCalculator kinship, List<KeepAdvice> cats, BreedingGoal goal)
    {
        var rooms = RoomCalculator.Compute(colony.Snapshot, colony.Catalog).Rooms.Where(r => r.Room.Length > 0).OrderByDescending(r => r.BreedingSuppressed ? int.MinValue : r.Stimulation).ToList();
        if (rooms.Count == 0 || cats.Count == 0)
        {
            return [];
        }

        var cap = Math.Max(RoomCalculator.CrowdingFreeCats, (cats.Count + rooms.Count - 1) / rooms.Count);
        var list = cats.OrderByDescending(c => c.Points).ThenBy(c => c.Cat.Id).ToList();
        var litters = new LitterOutlook?[rooms.Count, list.Count, list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            for (var j = i + 1; j < list.Count; j++)
            {
                var (a, b) = (list[i].Cat, list[j].Cat);
                if (!TeamPlanner.IsKitten(a) && !TeamPlanner.IsKitten(b) && LitterOutlook.CanPair(a, b))
                {
                    var kin = kinship.Kinship(a.Id, b.Id);
                    for (var r = 0; r < rooms.Count; r++)
                    {
                        litters[r, i, j] = litters[r, j, i] = LitterOutlook.Of(a, b, kin, rooms[r].Stimulation, goal);
                    }
                }
            }
        }

        var floor = litters.Cast<LitterOutlook?>().Where(l => l is { TooClose: false }).Select(l => l!.Value).DefaultIfEmpty(0).Max() - LitterSpan;

        // Start from where they live, as far as there is room.
        var members = rooms.Select(_ => new List<int>()).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var now = rooms.FindIndex(r => r.Room == list[i].Cat.Whereabouts.Room);
            members[now >= 0 && members[now].Count < cap ? now : members.FindIndex(m => m.Count < cap)].Add(i);
        }

        if (list.Count <= MaxCatsToShuffle)
        {
            Improve();
        }

        return [.. rooms.Select((r, i) => Describe(r, i, members[i])).Where(p => p.Cats.Count > 0)];

        double Score(int room, List<int> inside)
        {
            var sum = 0.0;
            foreach (var i in inside)
            {
                if (list[i].Cat.Whereabouts.Room == rooms[room].Room)
                {
                    sum += StayBonus;
                }

                if (list[i].BestPartner is { } mate && !rooms[room].BreedingSuppressed && inside.Any(j => list[j].Cat.Id == mate.Id))
                {
                    sum += BestPairBonus;
                }

                var partners = inside.Where(j => litters[room, i, j] is not null).Select(j => litters[room, i, j]!).ToList();
                if (partners.Count > 0 && !rooms[room].BreedingSuppressed)
                {
                    sum += partners.Average(l => l.TooClose ? -CloseKinCost : Math.Max(AnyPair, l.Value - floor));
                }
            }

            return sum;
        }

        // Moves and swaps, the best first, until none helps.
        void Improve()
        {
            for (var round = 0; round < 200; round++)
            {
                var best = (Gain: 1e-6, From: -1, To: -1, Cat: -1, Other: -1);
                var now = members.Select((m, r) => Score(r, m)).ToList();
                for (var from = 0; from < rooms.Count; from++)
                {
                    for (var to = 0; to < rooms.Count; to++)
                    {
                        if (from == to)
                        {
                            continue;
                        }

                        foreach (var cat in members[from])
                        {
                            var left = members[from].Where(x => x != cat).ToList();
                            if (members[to].Count < cap)
                            {
                                Try(left, [.. members[to], cat], -1);
                            }

                            foreach (var other in from < to ? members[to] : [])
                            {
                                Try([.. left, other], [.. members[to].Where(x => x != other), cat], other);
                            }

                            void Try(List<int> a, List<int> b, int other)
                            {
                                var gain = Score(from, a) + Score(to, b) - now[from] - now[to];
                                if (gain > best.Gain)
                                {
                                    best = (gain, from, to, cat, other);
                                }
                            }
                        }
                    }
                }

                if (best.Cat < 0)
                {
                    return;
                }

                members[best.From].Remove(best.Cat);
                members[best.To].Add(best.Cat);
                if (best.Other >= 0)
                {
                    members[best.To].Remove(best.Other);
                    members[best.From].Add(best.Other);
                }
            }
        }

        RoomPlan Describe(RoomStats room, int number, List<int> inside)
        {
            var pairs = (from i in inside from j in inside where i < j && litters[number, i, j] is not null select litters[number, i, j]!).OrderByDescending(l => l.Value).ToList();
            var close = pairs.Where(l => l.TooClose).ToList();
            var best = room.BreedingSuppressed ? null : pairs.FirstOrDefault(l => !l.TooClose);
            var note = room.BreedingSuppressed ? "No breeding here: something in the room prevents it."
                : best is null ? "No pair here tonight."
                : Inv($"{best.A.Name} and {best.B.Name}: a kitten can reach {best.Best}.{KeepOrGiveAdvisor.GoalNote(best, goal)} {KeepOrGiveAdvisor.Risk(best)}");
            if (close.Count > 0 && !room.BreedingSuppressed)
            {
                note += $" {close[0].A.Name} and {close[0].B.Name} are close relatives and could pair up too.";
            }

            var order = inside.Order().Select(i => new CatAdvice(list[i].Cat, StayText(list[i], room, pairs, goal), list[i], StayLabel(list[i]))).ToList();
            return new RoomPlan(room, order, best, note, close.Count > 0 && !room.BreedingSuppressed);
        }
    }

    /// <summary>What a kitten can become, in the goal's own terms.</summary>
    private static string Reach(LitterOutlook l, BreedingGoal goal) => goal.Kind == GoalKind.Perfect ? Inv($"up to {l.Sevens} of 7 stats at 7") : Inv($"up to {l.Best}");

    private static string? StayLabel(KeepAdvice a) => !TeamPlanner.IsKitten(a.Cat) ? Label(a) : Label(a) is { } l ? "Kitten, " + char.ToLowerInvariant(l[0]) + l[1..] : "Kitten";

    private static string StayText(KeepAdvice a, RoomStats room, List<LitterOutlook> pairs, BreedingGoal goal)
    {
        var moved = a.Cat.Whereabouts.Room == room.Room ? "" : "Move here. ";
        if (TeamPlanner.IsKitten(a.Cat))
        {
            return moved + (a.Litters is [var later, ..]
                ? Inv($"Keep: grown up tomorrow, then {later.PartnerOf(a.Cat.Id).Name} suits it ({Reach(later, goal)}).")
                : "Keep: grown up tomorrow.");
        }

        var mine = pairs.Where(l => !l.TooClose && (l.A.Id == a.Cat.Id || l.B.Id == a.Cat.Id)).ToList();
        return moved + (room.BreedingSuppressed || mine.Count == 0 ? "Rests tonight: no partner for it here."
            : Inv($"Breed with {mine[0].PartnerOf(a.Cat.Id).Name}: {Reach(mine[0], goal)}.") + (mine[0].DefectChance > 0 ? " " + KeepOrGiveAdvisor.Risk(mine[0]) : ""));
    }

    private static DayHeadline Headline(DayPlan plan, HouseBossSchedule boss)
    {
        if (boss is { Announced: true, DaysLeft: <= 1 })
        {
            return new DayHeadline("A house boss is coming", $"{boss.Boss?.Name ?? boss.NextId} comes {(boss.DaysLeft <= 0 ? "now" : "tomorrow")}. Your retired cats defend the house: see that the strongest are home.", true);
        }

        if (plan is { Nights: <= 1, Food: { } food })
        {
            return new DayHeadline("The food is running out", Inv($"{food} food for {Cats(plan.CatsAtHome)} at home, about one each a night. ")
                + (plan.TeamIsOut ? "Bring food home with the team that is out." : plan.Team.Count > 0 ? "Send a team today." : "Buy food, or give cats away."), true);
        }

        if (plan.GiveAway.Where(a => a.Keep.TinkTodayOnly).ToList() is { Count: > 0 } kittens)
        {
            return new DayHeadline(kittens.Count == 1 ? "A kitten for Tink, today only" : "Kittens for Tink, today only",
                $"Tink only takes kittens on their first day: {string.Join(", ", kittens.Select(k => k.Cat.Name))}.", false);
        }

        if (plan.GiveAway.Count > 0)
        {
            return new DayHeadline("Make room first", Inv($"You have {plan.Keep.Cats.Count(c => !c.IsStray)} cats and good places for {plan.Keep.Capacity}. Give away {string.Join(", ", plan.GiveAway.Select(k => k.Cat.Name))}."), false);
        }

        if (plan.TeamIsOut)
        {
            return new DayHeadline("Your team is out", "Set up the rooms for tonight, and reload the save when the team is home.", false);
        }

        return plan.Team.Count == TeamPlanner.MaxTeamSize && plan.TeamWarnings.Count == 0
            ? new DayHeadline("A good day for an expedition", "A full team is ready, and the others can breed at home.", false)
            : new DayHeadline("Stay home and breed", "The team you could send is short or weak. Stronger kittens make the next trip safer.", false);
    }

    private static string Cats(int n) => n == 1 ? "1 cat" : Inv($"{n} cats");

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
