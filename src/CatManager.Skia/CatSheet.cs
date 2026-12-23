using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.Skia;

/// <summary>A picture that goes with a line: an icon of the game, an item ("head:141") or a body part of the cat (a slot name).</summary>
/// <param name="Frame">The game's frame around it.</param>
/// <param name="Tint">Class colour "#RRGGBB" of the frame; null for the game's own.</param>
public sealed record SheetIcon(GameIconKind Kind, string Name, IconFrame Frame = IconFrame.None, string? Tint = null)
{
    /// <summary>An ability in a frame of its class's colour, as on the desktop.</summary>
    public static SheetIcon Ability(IGameCatalog catalog, string id)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var info = catalog.Ability(id);
        return new(GameIconKind.Ability, info?.Icon ?? id, IconFrame.Ability, ClassColours.Tint(catalog, info?.Class));
    }

    /// <summary>A passive or disorder in its frame, in the colour of the class it belongs to.</summary>
    public static SheetIcon Passive(IGameCatalog catalog, string id, int level)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var info = catalog.Passive(id);
        return new(GameIconKind.Passive, info?.IconFor(level) ?? id, info?.IsDisorder == true ? IconFrame.Disorder : IconFrame.Passive, ClassColours.Tint(catalog, info?.Class));
    }
}

/// <param name="Bad">A disorder, birth defect or injury.</param>
public sealed record SheetLine(string Title, string? Detail = null, string? Description = null, SheetIcon? Icon = null, bool Bad = false);

public sealed record SheetSection(string Title, IReadOnlyList<SheetLine> Lines);

/// <param name="Born">Heritable value: what kittens can inherit.</param>
/// <param name="Now">Born + levels + injuries; without items.</param>
public sealed record SheetStat(string Name, int Born, int Levels, int Injuries, int Now);

/// <summary>A related cat; <paramref name="Known"/> is false when the save has no record of it any more.</summary>
public sealed record SheetCat(CatId Id, string Label, bool Known);

/// <summary>What the phone's detail page says about a cat, in the words of the desktop's Cat Details.</summary>
public sealed record CatSheet(string Name, string Subtitle, string Status, IReadOnlyList<SheetStat> Stats, IReadOnlyList<SheetSection> Sections,
    IReadOnlyList<SheetCat> Parents, string? ParentsNote, IReadOnlyList<SheetCat> Children)
{
    /// <param name="classColours">Mutations in a box of the class's colour instead of the game's grey (the user's choice, as on the desktop).</param>
    public static CatSheet Of(CatOverview cat, ColonyModel colony, bool classColours = false)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(colony);
        var r = cat.Record;
        var catalog = colony.Catalog;
        var s = r.Stats;
        var room = Formatting.Room(cat.Whereabouts.Room);

        SheetLine Passive(PassiveSlot p, bool disorder) => new(catalog.Passive(p.Id)?.Name ?? p.Id, $"level {Text(p.Level)}", catalog.Passive(p.Id)?.Describe(p.Level),
            SheetIcon.Passive(catalog, p.Id, p.Level), disorder);
        SheetLine Ability(string id, string? detail) => new(catalog.Ability(id)?.Name ?? id, detail, catalog.Ability(id)?.Description,
            SheetIcon.Ability(catalog, id));
        SheetCat Link(CatId id) => colony.Cats.TryGetValue(id, out var o)
            ? new(id, $"{o.Name} ({Formatting.StatusShort(o.Whereabouts.Status)})", true)
            : new(id, $"#{id} (no record in save)", false);

        var sections = new List<SheetSection>
        {
            new("Abilities", [.. cat.ActiveAbilities.Select(a => Ability(a, null)), .. r.Abilities.Basic.Where(a => !CatAbilities.IsEmpty(a)).Select(a => Ability(a, "basic"))]),
            new("Passives", [.. cat.Passives.Select(p => Passive(p, false))]),
            new("Disorders", [.. cat.Disorders.Select(p => Passive(p, true))]),
            new("Mutations", [.. cat.Mutations.Select(m => Mutation(m, classColours ? ClassColours.Tint(catalog, r.Collar) : null))]),
            new("Items", [.. r.Equipment.Where(e => e.Item is not null).Select(e => Item(e, catalog))]),
            new("Injuries", [.. r.Injuries.Counts.Select((n, i) => (n, i)).Where(x => x.n > 0)
                .Select(x => new SheetLine(CatInjuries.Names[x.i].Replace('_', ' '), x.n > 1 ? $"× {Text(x.n)}" : null, Bad: true))]),
            new("Facts",
            [
                new("Generation", cat.Generation is { } g ? Text(g) : "unknown (no pedigree entry)"),
                new("Age", cat.AgeDays is { } age ? $"{Text(age)} days" : $"born day {Text(r.Birthday)}"),
                new("Life stage", r.Lifestage.ToString()),
                new("Retired", Retirement.Label(Retirement.Of(r))),
                new("HP", r.Campaign.Hp is { } hp ? Text(hp) : "not set"),
                new("Inbreeding", $"{Formatting.Percent(r.CoefficientOfInbreeding)} – {Descriptors.Label(Descriptors.Inbreeding(r.CoefficientOfInbreeding))}"),
            ]),
        };

        return new CatSheet(r.Name, $"{Formatting.SexGlyph(r.Sex)} {catalog.ClassName(r.Collar) ?? r.Collar} · level {Text(r.Level)} · #{r.Id}",
            Formatting.Status(cat.Whereabouts) + (room.Length > 0 ? " – " + room : ""),
            [.. Enum.GetValues<StatKind>().Select(k => new SheetStat(Formatting.StatShort(k), s.Heritable[k], s.Levelling[k], s.Injuries[k], s.Current[k])),
                new("Total", s.Heritable.Total, s.Levelling.Total, s.Injuries.Total, s.Current.Total)],
            [.. sections.Where(x => x.Lines.Count > 0)],
            [.. cat.Parents.Select(Link)],
            !cat.ParentageKnown ? "Parentage not recorded in the save" : cat.Parents.Count == 0 ? "Founder (no parents)" : null,
            [.. cat.Children.Distinct().Order().Select(Link)]);
    }

    private static SheetLine Mutation(CatMutation m, string? tint)
    {
        var kind = m.IsBirthDefect switch { true => "Birth defect", false => "Mutation", null => "Mutation table entry" };
        var mods = m.Info?.StatModifiers is { Count: > 0 } sm ? " · " + string.Join(", ", sm.Select(kv => $"{Formatting.StatShort(kv.Key)} {Formatting.WithSign(kv.Value)}")) : "";
        return new($"{m.Part}: {m.Info?.Label ?? "#" + Text(m.Index)}", kind + mods, m.Info?.Description,
            Enum.TryParse<BodyPartSlot>(m.Part, out _) ? new(GameIconKind.Mutation, m.Part, IconFrame.Box, tint) : null, m.IsBirthDefect == true);
    }

    private static SheetLine Item(EquipmentSlotState e, IGameCatalog catalog)
    {
        var item = e.Item!;
        var info = catalog.Item(item.Id);
        return new($"{e.Slot}: {info?.Name ?? item.Id}", item.UsesLeft < 0 ? null : $"uses left {Text(item.UsesLeft)}", info?.Description,
            info is { Slot: { } slot, Frame: { } frame } ? new(GameIconKind.Item, $"{slot.ToLowerInvariant()}:{Text(frame)}", IconFrame.Box) : null);
    }

    private static string Text(IFormattable v) => v.ToString(null, CultureInfo.InvariantCulture);
}

public enum CatListShow
{
    All,
    Living,
    DeadOrGone,
}

public enum CatListSort
{
    Name,
    Class,
    Level,
    Stats,
    Age,
}

/// <summary>Search, filter and order of the phone's cat list. Living cats always come first.</summary>
public static class CatList
{
    /// <param name="words">What else to search in for a cat (its tags and note); null for nothing.</param>
    public static IReadOnlyList<CatOverview> Arrange(ColonyModel colony, string? search, CatListShow show, CatListSort sort, Func<CatOverview, string>? words = null)
    {
        ArgumentNullException.ThrowIfNull(colony);
        string Class(CatOverview c) => colony.Catalog.ClassName(c.Record.Collar) ?? c.Record.Collar;
        var terms = (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = colony.Cats.Values
            .Where(c => show == CatListShow.All || (show == CatListShow.Living) == IsHere(c))
            .Where(c => terms.Length == 0 || terms.All(new[] { c.Name, Class(c), words?.Invoke(c) ?? "" }.ContainsWord));
        var here = found.OrderByDescending(IsHere);
        var sorted = sort switch
        {
            CatListSort.Class => here.ThenBy(Class, StringComparer.CurrentCultureIgnoreCase),
            CatListSort.Level => here.ThenByDescending(c => c.Record.Level),
            CatListSort.Stats => here.ThenByDescending(c => c.Record.Stats.Heritable.Total),
            CatListSort.Age => here.ThenBy(c => c.AgeDays ?? long.MaxValue),
            _ => here,
        };
        return [.. sorted.ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Id.Value)];
    }

    /// <summary>In the house or on an adventure.</summary>
    public static bool IsHere(CatOverview cat) => cat?.Whereabouts.Status is CatStatus.InHouse or CatStatus.OnAdventure;

    private static bool ContainsWord(this string[] fields, string word) => fields.Any(f => f.Contains(word, StringComparison.CurrentCultureIgnoreCase));
}
