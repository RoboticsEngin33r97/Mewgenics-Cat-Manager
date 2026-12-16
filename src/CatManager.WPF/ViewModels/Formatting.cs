using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.Models;

namespace CatManager.WPF.ViewModels;

/// <summary>Display text for enum values and numbers. All UI text is English, like the game data shown next to it.</summary>
public static class Formatting
{
    public static string Sex(Sex s) => s switch
    {
        Core.Models.Sex.Male => "Male",
        Core.Models.Sex.Female => "Female",
        Core.Models.Sex.Neutral => "Neutral",
        _ => $"Unknown ({(uint)s})",
    };

    public static string SexGlyph(Sex s) => s switch
    {
        Core.Models.Sex.Male => "♂",
        Core.Models.Sex.Female => "♀",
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

    public static string Room(string? room) => room switch
    {
        null => "",
        "" => "At the door",
        "Floor1_Small" => "1st floor, small",
        "Floor1_Large" => "1st floor, large",
        "Floor2_Small" => "2nd floor, small",
        "Floor2_Large" => "2nd floor, large",
        _ => room,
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
