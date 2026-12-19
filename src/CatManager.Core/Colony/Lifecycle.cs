using System.Globalization;
using CatManager.Core.Models;

namespace CatManager.Core.Colony;

/// <summary>What happened in a cat's life.</summary>
public enum LifeEventKind
{
    /// <summary>Born (the save's birthday), to its recorded parents, with its litter-mates.</summary>
    Born,
    /// <summary>Kittens born on one day with one partner.</summary>
    Litter,
    /// <summary>Joined a class (its collar). The save does not record when.</summary>
    Class,
    /// <summary>Expeditions: out now, came back (retired) or progress made. Not dated in the save.</summary>
    Adventure,
    /// <summary>Injuries the cat has taken (counters in the save). Not dated.</summary>
    Injury,
    /// <summary>Its age stage now (young, middle-aged, old).</summary>
    Lifestage,
    /// <summary>Still in the colony: in the house or out on an expedition.</summary>
    Alive,
    Died,
    /// <summary>Given to someone.</summary>
    Departed,
    /// <summary>Gone, and the save does not say where.</summary>
    Missing,
}

/// <summary>
/// One event in a cat's life. <paramref name="Day"/> is the game day when the save records one (null: the save keeps the
/// fact, not its date). <paramref name="Cats"/> are the other cats it involves (parents, partner, kittens).
/// </summary>
public sealed record LifeEvent(LifeEventKind Kind, long? Day, string Title, string Detail, IReadOnlyList<CatId> Cats);

/// <summary>A cat's whole life from the save: its events from birth to now or to its end.</summary>
/// <param name="End">Day it died, when the save records it; for a cat still in the colony, today.</param>
/// <param name="EndKnown">False when the life is over but the save has no day for its end.</param>
public sealed record CatLife(CatId Cat, long Born, long? End, bool EndKnown, CatStatus Status, IReadOnlyList<LifeEvent> Events)
{
    /// <summary>Days lived, when both ends are known.</summary>
    public long? Days => End - Born;
}

/// <summary>A cat's span in the colony, for the colony-wide lifelines.</summary>
public sealed record Lifeline(CatId Cat, string Name, long Born, long? End, CatStatus Status, IReadOnlyList<long> LitterDays);

/// <summary>
/// Reconstructs cats' lives from what the save keeps: birthday, death day (in the house), parents and children, status
/// flags (death cause, who a cat was given to, expedition flags), injury counters, campaign progress and life stage.
/// Facts the save keeps without a date are listed as such; nothing is dated by guess.
/// </summary>
public static class Lifecycle
{
    /// <summary>Reconstructs one cat's life from the save; facts without a date stay undated.</summary>
    public static CatLife Of(ColonyModel colony, CatId id)
    {
        ArgumentNullException.ThrowIfNull(colony);
        var cat = colony.Cats[id];
        var r = cat.Record;
        var events = new List<LifeEvent> { BornEvent(colony, cat) };

        events.AddRange(cat.Children
            .Where(colony.Cats.ContainsKey)
            .Select(k => colony.Cats[k])
            .GroupBy(k => (k.Record.Birthday, Partner: k.Parents.Where(p => p != id).Select(p => (CatId?)p).FirstOrDefault()))
            .OrderBy(g => g.Key.Birthday)
            .Select(g =>
            {
                var kittens = g.OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                var partner = g.Key.Partner is { } mate ? NameOf(colony, mate) : "an unrecorded partner";
                var title = kittens.Count == 1 ? $"Had a kitten with {partner}" : $"Had {kittens.Count} kittens with {partner}";
                IReadOnlyList<CatId> who = [.. (g.Key.Partner is { } p ? new[] { p } : []), .. kittens.Select(k => k.Id)];
                return new LifeEvent(LifeEventKind.Litter, g.Key.Birthday, title, string.Join(", ", kittens.Select(k => k.Name)), who);
            }));

        if (!string.IsNullOrEmpty(r.Collar) && r.Collar is not ("None" or "Colorless"))
        {
            var className = colony.Catalog.ClassName(r.Collar) ?? r.Collar;
            events.Add(new(LifeEventKind.Class, null, $"Became a {className}", $"Level {r.Level}. The save does not record when it joined the class.", []));
        }

        if (AdventureEvent(cat) is { } adventure)
        {
            events.Add(adventure);
        }

        if (r.Injuries.Total > 0)
        {
            var kinds = r.Injuries.Counts
                .Select((n, i) => (n, Name: CatInjuries.Names[i]))
                .Where(x => x.n > 0)
                .Select(x => x.n == 1 ? Pretty(x.Name) : $"{Pretty(x.Name)} ×{x.n}");
            events.Add(new(LifeEventKind.Injury, null, r.Injuries.Total == 1 ? "Was injured" : $"Was injured {r.Injuries.Total} times",
                string.Join(", ", kinds), []));
        }

        var (end, endKnown) = EndOf(colony, cat);
        events.Add(EndEvent(cat, end, colony.Snapshot.CurrentDay));
        return new CatLife(id, r.Birthday, end, endKnown, cat.Whereabouts.Status, events);
    }

    /// <summary>Every cat's span, oldest first.</summary>
    public static IReadOnlyList<Lifeline> Lifelines(ColonyModel colony)
    {
        ArgumentNullException.ThrowIfNull(colony);
        return [.. colony.Cats.Values
            .Select(c => new Lifeline(c.Id, c.Name, c.Record.Birthday, EndOf(colony, c).End, c.Whereabouts.Status,
                [.. c.Children.Where(colony.Cats.ContainsKey).Select(k => colony.Cats[k].Record.Birthday).Distinct().Order()]))
            .OrderBy(l => l.Born)
            .ThenBy(l => l.Cat.Value)];
    }

    /// <summary>The last day of a cat's life: the death day, or today while it is still in the colony.</summary>
    public static (long? End, bool Known) EndOf(ColonyModel colony, CatOverview cat)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(cat);
        return cat.Whereabouts.Status switch
        {
            CatStatus.InHouse or CatStatus.OnAdventure => (colony.Snapshot.CurrentDay, colony.Snapshot.CurrentDay is not null),
            _ when cat.Record.DeathdayHouse is { } day => (day, true),
            _ => (null, false),
        };
    }

    private static LifeEvent BornEvent(ColonyModel colony, CatOverview cat)
    {
        var parents = cat.Parents;
        string detail;
        if (!cat.ParentageKnown)
        {
            detail = "The save has no parents for it.";
        }
        else if (parents.Count == 0)
        {
            detail = cat.Record.Birthday < 0 ? "One of the colony's first cats." : "A stray: it came without known parents.";
        }
        else
        {
            detail = "Parents: " + string.Join(" and ", parents.Select(p => NameOf(colony, p)));
        }

        var mates = parents.Count == 0 ? [] : colony.Cats.Values
            .Where(o => o.Id != cat.Id && o.Record.Birthday == cat.Record.Birthday && o.Parents.Count == parents.Count && o.Parents.All(parents.Contains))
            .OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (mates.Count > 0)
        {
            detail += ". Litter-mates: " + string.Join(", ", mates.Select(m => m.Name));
        }

        var stray = cat.ParentageKnown && parents.Count == 0 && cat.Record.Birthday >= 0;
        return new LifeEvent(LifeEventKind.Born, cat.Record.Birthday, stray ? "Joined the colony as a stray" : "Born", stray ? "It came without known parents; the day is the birthday the save gives it." : detail, [.. parents, .. mates.Select(m => m.Id)]);
    }

    private static LifeEvent? AdventureEvent(CatOverview cat)
    {
        var r = cat.Record;
        var facts = new List<string>();
        if (r.Progress.CompletedAct > 0 || r.Progress.CompletedChapter > 0)
        {
            facts.Add(string.Create(CultureInfo.InvariantCulture, $"furthest progress stored: act {r.Progress.CompletedAct}, chapter {r.Progress.CompletedChapter}"));
        }

        var zones = System.Numerics.BitOperations.PopCount(r.Progress.ClearedZonesBits);
        if (zones > 0)
        {
            facts.Add(zones == 1 ? "cleared 1 zone" : $"cleared {zones} zones");
        }

        var bosses = r.Progress.HouseBossKills.Sum(b => b);
        if (bosses > 0)
        {
            facts.Add(bosses == 1 ? "beat 1 boss" : $"beat {bosses} bosses");
        }

        var detail = facts.Count > 0 ? char.ToUpperInvariant(facts[0][0]) + string.Join(", ", facts)[1..] + "." : "";
        if (cat.Whereabouts.Status == CatStatus.OnAdventure || r.Flags.HasFlag(CatStatusBits.OnAdventure))
        {
            return new(LifeEventKind.Adventure, null, "Out on an expedition now", detail, []);
        }

        if (r.Flags.HasFlag(CatStatusBits.Retired))
        {
            return new(LifeEventKind.Adventure, null, "Came back from an expedition", (detail + " It retired from adventuring.").Trim(), []);
        }

        return facts.Count > 0 ? new(LifeEventKind.Adventure, null, "Went adventuring", detail, []) : null;
    }

    private static LifeEvent EndEvent(CatOverview cat, long? end, long? today)
    {
        var w = cat.Whereabouts;
        var stage = cat.Record.Lifestage switch
        {
            Lifestage.Young => "young",
            Lifestage.Midage => "middle-aged",
            Lifestage.Old => "old",
            _ => "of unknown age",
        };
        var age = cat.AgeDays is { } a && w.Status is CatStatus.InHouse or CatStatus.OnAdventure ? $"{a} days old, {stage}" : stage;
        return w.Status switch
        {
            CatStatus.InHouse => new(LifeEventKind.Alive, today, "Alive, in the house", $"Now {age}.", []),
            CatStatus.OnAdventure => new(LifeEventKind.Alive, today, "Alive, on an expedition", $"Now {age}.", []),
            CatStatus.Dead => new(LifeEventKind.Died, end, w.DeathCause switch
            {
                DeathCause.OldAge => "Died of old age",
                DeathCause.Battle => "Died in battle",
                _ => "Died",
            }, end is null ? $"The save does not record the day. It was {stage}." : $"It was {stage}.", []),
            CatStatus.Departed => new(LifeEventKind.Departed, end, "Given to " + Recipient(w.DepartedTo),
                "It left the colony; the save does not record the day.", []),
            _ => new(LifeEventKind.Missing, end, "Left the colony", "The save does not say where it went or when.", []),
        };
    }

    public static string Recipient(DepartureRecipient? r) => r switch
    {
        DepartureRecipient.DrBeanies => "Dr. Beanies",
        DepartureRecipient.OrganGrinder => "the Organ Grinder",
        DepartureRecipient.BabyJack => "Baby Jack",
        null => "someone",
        _ => r.Value.ToString(),
    };

    private static string NameOf(ColonyModel colony, CatId id) =>
        colony.Cats.TryGetValue(id, out var c) ? c.Name : $"an unknown cat (#{id.Value})";

    private static string Pretty(string injury)
    {
        var s = injury.Replace('_', ' ');
        return char.ToUpperInvariant(s[0]) + s[1..];
    }
}
