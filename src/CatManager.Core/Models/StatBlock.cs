namespace CatManager.Core.Models;

/// <summary>Seven stat values in record order (Str, Dex, Con, Int, Spd, Cha, Lck).</summary>
public sealed record StatBlock(int Strength, int Dexterity, int Constitution, int Intelligence, int Speed, int Charisma, int Luck)
{
    public const int Count = 7;

    /// <summary>Builds a stat block from seven values in the order of <see cref="StatKind"/>.</summary>
    public static StatBlock FromSpan(ReadOnlySpan<int> v)
    {
        if (v.Length != Count)
        {
            throw new ArgumentException($"Expected {Count} values, got {v.Length}.", nameof(v));
        }

        return new StatBlock(v[0], v[1], v[2], v[3], v[4], v[5], v[6]);
    }

    public int this[StatKind kind] => kind switch
    {
        StatKind.Strength => Strength,
        StatKind.Dexterity => Dexterity,
        StatKind.Constitution => Constitution,
        StatKind.Intelligence => Intelligence,
        StatKind.Speed => Speed,
        StatKind.Charisma => Charisma,
        StatKind.Luck => Luck,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public int Total => Strength + Dexterity + Constitution + Intelligence + Speed + Charisma + Luck;

    /// <summary>Adds two stat blocks stat by stat.</summary>
    public static StatBlock operator +(StatBlock a, StatBlock b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return new StatBlock(a.Strength + b.Strength, a.Dexterity + b.Dexterity, a.Constitution + b.Constitution,
            a.Intelligence + b.Intelligence, a.Speed + b.Speed, a.Charisma + b.Charisma, a.Luck + b.Luck);
    }

    public static StatBlock Add(StatBlock a, StatBlock b) => a + b;
}

/// <summary>
/// The three stat layers stored per cat. They are kept apart on purpose:
/// only <see cref="Heritable"/> is passed on to kittens.
/// </summary>
/// <param name="Heritable">Base stats the cat was born with; these are what children inherit.</param>
/// <param name="Levelling">Deltas from levelling up and events.</param>
/// <param name="Injuries">Deltas from injuries (zero or negative).</param>
public sealed record CatStats(StatBlock Heritable, StatBlock Levelling, StatBlock Injuries)
{
    /// <summary>Permanent stats as shown outside battle (equipment and temporary battle modifiers not included).</summary>
    public StatBlock Current => Heritable + Levelling + Injuries;
}
