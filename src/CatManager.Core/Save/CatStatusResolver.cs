using CatManager.Core.Models;

namespace CatManager.Core.Save;

/// <summary>Derived whereabouts of a cat.</summary>
public sealed record CatWhereabouts(CatStatus Status, string? Room, DepartureRecipient? DepartedTo, DeathCause? DeathCause);

/// <summary>
/// Derives where a cat is from the save. Order matters: dead beats everything, then departures,
/// then house and adventure membership. Anything else is reported as <see cref="CatStatus.Unknown"/>,
/// never guessed.
/// </summary>
public static class CatStatusResolver
{
    private static readonly (CatStatusBits Flag, DepartureRecipient Recipient)[] Departures =
    [
        (CatStatusBits.DonatedToDrBeanies, DepartureRecipient.DrBeanies),
        (CatStatusBits.DonatedToButch, DepartureRecipient.Butch),
        (CatStatusBits.DonatedToTink, DepartureRecipient.Tink),
        (CatStatusBits.DonatedToTracy, DepartureRecipient.Tracy),
        (CatStatusBits.DonatedToOrganGrinder, DepartureRecipient.OrganGrinder),
        (CatStatusBits.DonatedToFrank, DepartureRecipient.Frank),
        (CatStatusBits.DonatedToBabyJack, DepartureRecipient.BabyJack),
    ];

    /// <summary>Where the cat is: dead first, then given away, then in the house or on an adventure; otherwise Unknown, never guessed.</summary>
    public static CatWhereabouts Resolve(CatRecord cat, string? houseRoom, bool inAdventureParty)
    {
        ArgumentNullException.ThrowIfNull(cat);
        var f = cat.Flags;
        if (f.HasFlag(CatStatusBits.Dead) || cat.Campaign.Dead)
        {
            var cause = f.HasFlag(CatStatusBits.DiedOfOldAge) ? DeathCause.OldAge
                : f.HasFlag(CatStatusBits.DiedInBattle) ? DeathCause.Battle
                : DeathCause.NotRecorded;
            return new CatWhereabouts(CatStatus.Dead, null, null, cause);
        }

        foreach (var (flag, recipient) in Departures)
        {
            if (f.HasFlag(flag))
            {
                return new CatWhereabouts(CatStatus.Departed, null, recipient, null);
            }
        }

        if (houseRoom is not null)
        {
            return new CatWhereabouts(CatStatus.InHouse, houseRoom, null, null);
        }

        if (inAdventureParty || f.HasFlag(CatStatusBits.OnAdventure))
        {
            return new CatWhereabouts(CatStatus.OnAdventure, null, null, null);
        }

        return new CatWhereabouts(CatStatus.Unknown, null, null, null);
    }
}
