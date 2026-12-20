using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CatManager.WPF.ViewModels;

/// <summary>One registry row. Flat properties so every column sorts natively.</summary>
public sealed partial class CatRowViewModel : ObservableObject
{
    public CatRowViewModel(CatOverview cat, IGameCatalog catalog, bool isFavorite, IReadOnlyCollection<string> tags)
    {
        ArgumentNullException.ThrowIfNull(cat);
        ArgumentNullException.ThrowIfNull(catalog);
        Overview = cat;
        var r = cat.Record;
        var h = r.Stats.Heritable;
        ClassName = catalog.ClassName(r.Collar) ?? r.Collar;
        Strength = h.Strength;
        Dexterity = h.Dexterity;
        Constitution = h.Constitution;
        Intelligence = h.Intelligence;
        Speed = h.Speed;
        Charisma = h.Charisma;
        Luck = h.Luck;
        TotalBase = h.Total;
        MutationCount = cat.Mutations.Count(m => m.IsBirthDefect == false);
        var unknownKind = cat.Mutations.Any(m => m.IsBirthDefect is null);
        DefectCount = unknownKind ? null : cat.Mutations.Count(m => m.IsBirthDefect == true);
        MutationTableEntries = cat.Mutations.Count;
        IsFavorite = isFavorite;
        Tags = string.Join(", ", tags);
    }

    public CatOverview Overview { get; }

    /// <summary>The look of a living cat, for the blinking portrait; null for dead cats.</summary>
    public CatManager.Core.Models.CatAppearance? LiveAppearance =>
        Overview.Whereabouts.Status == CatManager.Core.Models.CatStatus.Dead ? null : CatManager.WPF.Portraits.CatColours.Of(Overview.Record);
    public long Id => Overview.Id.Value;
    public string Name => Overview.Name;
    public string ClassName { get; }
    public int? Generation => Overview.Generation;
    public string Sex => Formatting.Sex(Overview.Record.Sex);
    public string SexGlyph => Formatting.SexGlyph(Overview.Record.Sex);
    public CatManager.WPF.Portraits.IconRef SexIcon => CatManager.WPF.Portraits.TraitIcons.Sex(Overview.Record.Sex);
    public string Status => Formatting.Status(Overview.Whereabouts);
    public CatStatus StatusKind => Overview.Whereabouts.Status;
    public string Room => Formatting.Room(Overview.Whereabouts.Room);
    public int Level => Overview.Record.Level;
    public long? Age => Overview.AgeDays;
    public RetirementStatus RetirementKind => CatManager.Core.Colony.Retirement.Of(Overview.Record);

    /// <summary>"No", "Retired" or "Super Retired" (sorts in that order).</summary>
    public string Retirement => CatManager.Core.Colony.Retirement.Label(RetirementKind);

    /// <summary>The crown the game shows for it; null when not retired.</summary>
    public CatManager.WPF.Portraits.IconRef? RetirementIcon => CatManager.WPF.Portraits.UiIcons.Crown(Overview.Record);
    public int Strength { get; }
    public int Dexterity { get; }
    public int Constitution { get; }
    public int Intelligence { get; }
    public int Speed { get; }
    public int Charisma { get; }
    public int Luck { get; }
    public int TotalBase { get; }

    /// <summary>Mutations that game data confirms are not birth defects. Without game data: entries of unknown kind are not counted here.</summary>
    public int MutationCount { get; }

    /// <summary>Birth defects; null when some entries cannot be classified (no game data).</summary>
    public int? DefectCount { get; }

    public int MutationTableEntries { get; }
    public int AbilityCount => Overview.ActiveAbilities.Count;
    public int PassiveCount => Overview.Passives.Count;
    public int DisorderCount => Overview.Disorders.Count;
    public double Inbreeding => Overview.CoefficientOfInbreeding;
    public string InbreedingText => Formatting.Percent(Inbreeding);

    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    [ObservableProperty]
    public partial string Tags { get; set; }

    /// <summary>The cat's face drawn from the game's art; null until drawn or when unavailable.</summary>
    [ObservableProperty]
    public partial System.Windows.Media.ImageSource? Portrait { get; set; }
}
