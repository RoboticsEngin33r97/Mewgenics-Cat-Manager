using CatManager.Analytics;
using CatManager.Breeding.Genetics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.Skia;

/// <summary>What the user asks of the phone's Team Builder.</summary>
/// <param name="Classes">Ids of the unlocked classes; null for the basic ones, until the user has ticked any.</param>
public sealed record TeamWishes(IReadOnlySet<string>? Classes = null, int Size = TeamPlanner.MaxTeamSize, bool LeaveBreeders = true, bool WeighAbilities = true, int Difficulty = 0);

/// <summary>The phone's Team Builder: the desktop's suggestions (<see cref="AdventureGuide"/>) for a small screen.</summary>
public sealed record TeamSheet(string Summary, IReadOnlyList<AdventureTeam> Teams)
{
    /// <summary>The classes a collar can give, the basic ones first.</summary>
    public static IReadOnlyList<ClassInfo> Classes(IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return [.. catalog.Classes.Where(c => !ClassAdvisor.IsCollarless(c.Id)).OrderBy(c => c.Advanced).ThenBy(c => c.Name, StringComparer.CurrentCulture)];
    }

    /// <summary>The classes in use: what the user ticked, else the basic ones.</summary>
    public static IReadOnlySet<string> Ticked(IGameCatalog catalog, TeamWishes wishes)
    {
        ArgumentNullException.ThrowIfNull(wishes);
        return Classes(catalog).Where(c => wishes.Classes?.Contains(c.Id) ?? !c.Advanced).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static TeamSheet Of(ColonyModel colony, KinshipCalculator kinship, Func<CatId, bool> isFavourite, TeamWishes wishes)
    {
        ArgumentNullException.ThrowIfNull(colony);
        ArgumentNullException.ThrowIfNull(wishes);
        var keepHome = BreedingAdvisor.KeepHome(colony, kinship, isFavourite);
        var breeders = KeepOrGiveAdvisor.Breeders(colony, kinship, isFavourite);
        var options = new TeamOptions(Ticked(colony.Catalog, wishes), wishes.Size, LeaveHome: wishes.LeaveBreeders ? keepHome : null, Breeders: breeders,
            Abilities: TeamAbilityWeights.Default with { WeighAbilities = wishes.WeighAbilities })
        {
            Difficulty = colony.Catalog.Difficulties.FirstOrDefault(d => d.Level == wishes.Difficulty),
        };
        var result = AdventureGuide.Suggest(colony, options);
        return new TeamSheet(AdventureGuide.Summary(result, options), result.Teams);
    }

    /// <summary>The collar of a class, as the game draws it.</summary>
    public static SheetIcon Collar(string classId) => new(GameIconKind.Collar, classId, IconFrame.None, null);
}
