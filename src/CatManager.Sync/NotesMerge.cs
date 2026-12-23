namespace CatManager.Sync;

/// <summary>The user's own data about a cat, as it travels between the phone and the computer.</summary>
public sealed record CatNotes(string Note, IReadOnlyList<string> Tags, bool Favorite)
{
    public static CatNotes Empty { get; } = new("", [], false);

    /// <summary>The tags of a line like "tank, best breeder"; the same tag twice counts once.</summary>
    public static IReadOnlyList<string> ParseTags(string? line) =>
        [.. (line ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Windows and Android end lines differently; that alone is not an edit.</summary>
    internal static bool SameText(string a, string b) => Lines(a) == Lines(b);

    internal static string Lines(string text) => text.ReplaceLineEndings("\n");

    public bool SameAs(CatNotes other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return SameText(Note, other.Note) && Favorite == other.Favorite && Tags.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(other.Tags);
    }
}

/// <summary>
/// Joins edits made on two devices since they last agreed. No clocks are compared, so a wrong clock cannot lose an edit:
/// what matters is what each side changed from the last common version.
/// </summary>
public static class NotesMerge
{
    /// <summary>Marks the second text when a note was changed on both devices.</summary>
    public const string PhoneHeading = "--- From the phone ---";

    /// <param name="common">What both devices had when they last synced.</param>
    /// <param name="computer">What the computer has now.</param>
    /// <param name="phone">What the phone has now.</param>
    public static CatNotes Merge(CatNotes common, CatNotes computer, CatNotes phone)
    {
        ArgumentNullException.ThrowIfNull(common);
        ArgumentNullException.ThrowIfNull(computer);
        ArgumentNullException.ThrowIfNull(phone);
        var ignoreCase = StringComparer.OrdinalIgnoreCase;
        var added = phone.Tags.Except(common.Tags, ignoreCase);
        var removed = common.Tags.Except(phone.Tags, ignoreCase);
        return new CatNotes(
            Note(common.Note, computer.Note, phone.Note),
            [.. computer.Tags.Except(removed, ignoreCase).Union(added, ignoreCase)],
            phone.Favorite != common.Favorite ? phone.Favorite : computer.Favorite);
    }

    private static string Note(string common, string computer, string phone)
    {
        // The last check makes a repeated sync harmless: when the answer to the first one was lost, the text is already in.
        if (CatNotes.SameText(phone, common) || CatNotes.SameText(phone, computer)
            || (phone.Length > 0 && CatNotes.Lines(computer).EndsWith(PhoneHeading + "\n" + CatNotes.Lines(phone), StringComparison.Ordinal)))
        {
            return computer;
        }

        if (CatNotes.SameText(computer, common) || computer.Length == 0)
        {
            return phone;
        }

        // Cleared on the phone but rewritten on the computer: the text wins over the deletion.
        return phone.Length == 0 ? computer : $"{computer}\n\n{PhoneHeading}\n{phone}";
    }
}
