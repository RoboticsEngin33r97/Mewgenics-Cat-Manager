using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.WPF.Portraits;

/// <summary>A label with the game's icon in front of it (table headers, field names); shown by an implicit template in Shared.xaml.</summary>
public sealed record IconLabel(IconRef Icon, string Text, string? ToolTip = null)
{
    public override string ToString() => Text;
}

/// <summary>
/// The game's small interface icons (swfs/ui.swf <c>FontIcon_*</c>, the icons the game puts in its text): stats, health,
/// mutations, room values, kittens, retirement, love and the classes. Drawn from the user's installation, never bundled.
/// </summary>
public static class UiIcons
{
    private static IconRef Font(string name, string title, string? description = null) => new(GameIconKind.Symbol, "FontIcon_" + name, Title: title, Description: description);

    public static IconRef Stat(StatKind stat) => stat switch
    {
        StatKind.Strength => Font("str", "Strength"),
        StatKind.Dexterity => Font("dex", "Dexterity"),
        StatKind.Constitution => Font("con", "Constitution"),
        StatKind.Intelligence => Font("int", "Intelligence"),
        StatKind.Speed => Font("spd", "Speed"),
        StatKind.Charisma => Font("cha", "Charisma"),
        _ => Font("lck", "Luck"),
    };

    public static IconRef Health { get; } = Font("health", "Health");
    public static IconRef Mutation { get; } = Font("evolution", "Mutation");
    public static IconRef Stimulation { get; } = Font("stimulation", "Stimulation");
    public static IconRef Comfort { get; } = Font("comfort", "Comfort");
    public static IconRef Appeal { get; } = Font("appeal", "Appeal");
    public static IconRef Kitten { get; } = new(GameIconKind.Symbol, "Fonticon_kitten", Title: "Kittens");
    public static IconRef Retired { get; } = Font("retired", "Retired");
    public static IconRef Heart { get; } = Font("heart", "Lover");
    public static IconRef Rival { get; } = Font("sword", "Rival");
    public static IconRef Level { get; } = Font("star2", "Level");
    public static IconRef Shield { get; } = new(GameIconKind.Symbol, "RawFontIcon_shield", Title: "Shield");

    /// <summary>
    /// The crown the game puts on a retired cat (a burning one when Super Retired), from swfs/catparts.swf; null for a cat
    /// that is not retired. Which crown per act and chapter is ESTIMATED (<see cref="CatManager.Core.Colony.Retirement.CrownFrame"/>).
    /// </summary>
    public static IconRef? Crown(CatRecord record)
    {
        var status = CatManager.Core.Colony.Retirement.Of(record);
        return CatManager.Core.Colony.Retirement.CrownFrame(record) is { } frame
            ? new(GameIconKind.Crown, frame.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Title: CatManager.Core.Colony.Retirement.Label(status), Description: CatManager.Core.Colony.Retirement.Explain(status))
            : null;
    }

    /// <summary>The game's own retirement icon as a column header label.</summary>
    public static IconLabel RetirementLabel { get; } = new(Retired, "Retirement", "Retired: no more adventures. Super Retired: beat a House Boss, cannot defend the house again.");

    /// <summary>The class's icon (ui.swf FontIcon_&lt;class&gt;); Colorless for a cat without a class.</summary>
    public static IconRef Class(string classId, string? name = null) => Font(classId, name ?? classId);

    public static IconLabel Str { get; } = new(Stat(StatKind.Strength), "STR", "Strength");
    public static IconLabel Dex { get; } = new(Stat(StatKind.Dexterity), "DEX", "Dexterity");
    public static IconLabel Con { get; } = new(Stat(StatKind.Constitution), "CON", "Constitution");
    public static IconLabel Intl { get; } = new(Stat(StatKind.Intelligence), "INT", "Intelligence");
    public static IconLabel Spd { get; } = new(Stat(StatKind.Speed), "SPD", "Speed");
    public static IconLabel Cha { get; } = new(Stat(StatKind.Charisma), "CHA", "Charisma");
    public static IconLabel Lck { get; } = new(Stat(StatKind.Luck), "LCK", "Luck");
    public static IconLabel MutationsLabel { get; } = new(Mutation, "Mutations");
    public static IconLabel LevelLabel { get; } = new(Level, "Level");
    public static IconLabel StimulationLabel { get; } = new(Stimulation, "Room Stimulation");
}
