using CatManager.Analytics;
using CatManager.Core.GameData;
using CatManager.Infrastructure;

namespace CatManager.WPF.Services;

/// <summary>The player's goal as the advice uses it, from the settings.</summary>
public static class AdviceGoal
{
    public static BreedingGoal Of(AppSettings settings, IGameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return BreedingGoal.Of(catalog, settings.Goal, settings.WantedClasses);
    }

    /// <summary>The settings the advice on keeping and breeding depends on; equal keys give equal advice.</summary>
    public static (Core.Models.GoalKind Goal, IReadOnlyList<string>? Classes, int? Keep) Key(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return (settings.Goal, settings.WantedClasses, settings.CatsToKeep);
    }
}
