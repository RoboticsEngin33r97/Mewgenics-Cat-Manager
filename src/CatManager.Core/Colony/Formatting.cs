using System.Globalization;
using CatManager.Core.Models;
using CatManager.Core.Save;

namespace CatManager.Core.Colony;

/// <summary>Display text for enum values and numbers. Shared by the desktop and the phone app. All UI text is English, like the game data shown next to it.</summary>
public static class Formatting
{
    public static string Sex(Sex s) => s switch
    {
        Models.Sex.Male => "Male",
        Models.Sex.Female => "Female",
        Models.Sex.Neutral => "Neutral",
        _ => $"Unknown ({(uint)s})",
    };

    public static string SexGlyph(Sex s) => s switch
    {
        Models.Sex.Male => "♂",
        Models.Sex.Female => "♀",
        _ => "⚲",
    };

    public static string Status(CatWhereabouts w)
    {
        ArgumentNullException.ThrowIfNull(w);
        return w.Status switch
        {
            CatStatus.InHouse => "In house",
            CatStatus.OnAdventure => "On adventure",
            CatStatus.Dead => w.DeathCause switch
            {
                DeathCause.OldAge => "Dead (old age)",
                DeathCause.Battle => "Dead (battle)",
                _ => "Dead",
            },
            CatStatus.Departed => "Given to " + Recipient(w.DepartedTo),
            _ => "Unknown",
        };
    }

    public static string StatusShort(CatStatus s) => s switch
    {
        CatStatus.InHouse => "In house",
        CatStatus.OnAdventure => "On adventure",
        CatStatus.Dead => "Dead",
        CatStatus.Departed => "Departed",
        _ => "Unknown",
    };

    public static string Recipient(DepartureRecipient? r) => r switch
    {
        DepartureRecipient.DrBeanies => "Dr. Beanies",
        DepartureRecipient.OrganGrinder => "the Organ Grinder",
        DepartureRecipient.BabyJack => "Baby Jack",
        null => "?",
        _ => r.Value.ToString(),
    };

    /// <summary>A room's name as the player sees the house: the save's "Large" is the left room and "Small" the right one, though they are equally big.</summary>
    public static string Room(string? room) => room switch
    {
        null => "",
        "" => "At the door",
        "Floor1_Small" => "Right room",
        "Floor1_Large" => "Left room",
        "Floor2_Small" => "Right room, 2nd floor",
        "Floor2_Large" => "Left room, 2nd floor",
        _ => room.Replace('_', ' '),
    };

    public static string StatShort(StatKind k) => k switch
    {
        StatKind.Strength => "STR",
        StatKind.Dexterity => "DEX",
        StatKind.Constitution => "CON",
        StatKind.Intelligence => "INT",
        StatKind.Speed => "SPD",
        StatKind.Charisma => "CHA",
        _ => "LCK",
    };

    public static string Percent(double v) => (v * 100).ToString("0.##", CultureInfo.InvariantCulture) + " %";

    public static string WithSign(int v) => v.ToString("+0;-0;0", CultureInfo.InvariantCulture);
}
