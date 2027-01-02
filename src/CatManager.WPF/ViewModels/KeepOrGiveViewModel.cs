using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>One NPC that takes cats, as a card at the top of the page.</summary>
public sealed record RecipientCard(string Name, string Wants, string Status, string Next, string Sent, string Source, bool Taking);

/// <summary>Whether one NPC takes the selected cat.</summary>
public sealed record GiftRow(string Name, string Takes, string Why, string Status, string Next, bool? Fits, bool Best);

/// <summary>A living cat and the suggestion for it.</summary>
public sealed record KeepRow(CatId Id, int Rank, string Name, KeepVerdict Verdict, string VerdictText, string Score, string Where,
    string BestGift, string Pros, string Cons, IReadOnlyList<PairReason> Reasons, IReadOnlyList<GiftRow> Gifts, bool InHouse)
{
    public Sex? Sex { get; init; }
}

/// <summary>
/// Keep or give away: which living cats are worth keeping for breeding, which could go, and which NPC would take them.
/// The suggestion is this app's own weighting (ESTIMATED); who takes which cats is from the game and the wiki.
/// </summary>
public sealed partial class KeepOrGiveViewModel : ObservableObject
{
    public const string AllVerdicts = "All cats";
    public const string KeepText = "Keep";
    public const string ConsiderText = "Consider";
    public const string GiveText = "Give away";

    private readonly ColonyService _colony;
    private readonly SettingsService _settings;
    private IReadOnlyList<KeepRow> _all = [];

    public KeepOrGiveViewModel(ColonyService colony, SettingsService settings)
    {
        _colony = colony;
        _settings = settings;
        var key = AdviceGoal.Key(settings.Current);
        settings.Changed += (_, _) =>
        {
            if (AdviceGoal.Key(settings.Current) != key)
            {
                key = AdviceGoal.Key(settings.Current);
                Compute();
            }
        };
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Compute();
            }
        };
        _colony.MetadataChanged += (_, _) => Compute();
        Compute();
    }

    public event EventHandler<CatId>? DetailsRequested;

    public IReadOnlyList<string> Filters { get; } = [AllVerdicts, KeepText, ConsiderText, GiveText];

    public ObservableCollection<KeepRow> Rows { get; } = [];
    public ObservableCollection<RecipientCard> Recipients { get; } = [];

    [ObservableProperty] public partial string Filter { get; set; } = AllVerdicts;

    /// <summary>Show only cats in the house: a cat on an adventure has to come home before it can be sent.</summary>
    [ObservableProperty] public partial bool InHouseOnly { get; set; }

    [ObservableProperty] public partial KeepRow? Selected { get; set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial bool HasColony { get; private set; }

    partial void OnFilterChanged(string value) => ApplyFilter();

    partial void OnInHouseOnlyChanged(bool value) => ApplyFilter();

    [RelayCommand]
    private void OpenDetails(KeepRow? row)
    {
        if ((row ?? Selected) is { } r)
        {
            DetailsRequested?.Invoke(this, r.Id);
        }
    }

    private void Compute()
    {
        var keep = Selected?.Id;
        Recipients.Clear();
        if (_colony.Colony is not { } colony)
        {
            HasColony = false;
            _all = [];
            ApplyFilter();
            Summary = "";
            return;
        }

        HasColony = true;
        var result = KeepOrGiveAdvisor.Advise(colony, _colony.Kinship, _colony.IsFavorite, _settings.Current.CatsToKeep, AdviceGoal.Of(_settings.Current, colony.Catalog));
        foreach (var r in result.Recipients)
        {
            Recipients.Add(new RecipientCard(r.Name, r.Wants, TakingText(r), r.Next is null ? "" : "Next reward: " + r.NextText,
                Inv($"You have sent {r.CatsSent} cat{(r.CatsSent == 1 ? "" : "s")}"),
                $"{r.Source} ({r.Confidence.ToString().ToUpperInvariant()})", r.Accepting == true && r.TakesLivingCats));
        }

        _all = result.Cats.Select((a, i) => Row(a, i + 1)).ToList();
        var counts = result.Cats.GroupBy(a => a.Verdict).ToDictionary(g => g.Key, g => g.Count());
        Summary = Inv($"{result.Cats.Count} living cats: {counts.GetValueOrDefault(KeepVerdict.Keep)} to keep, {counts.GetValueOrDefault(KeepVerdict.Consider)} to consider, {counts.GetValueOrDefault(KeepVerdict.GiveAway)} to give away. Good places for {result.Capacity}; change the number in Settings.");
        ApplyFilter();
        Selected = Rows.FirstOrDefault(r => r.Id == keep) ?? Rows.FirstOrDefault();
    }

    private void ApplyFilter()
    {
        var keep = Selected?.Id;
        Rows.Clear();
        foreach (var r in _all.Where(r => (!InHouseOnly || r.InHouse) && Filter switch
                 {
                     KeepText => r.Verdict == KeepVerdict.Keep,
                     ConsiderText => r.Verdict == KeepVerdict.Consider,
                     GiveText => r.Verdict == KeepVerdict.GiveAway,
                     _ => true,
                 }))
        {
            Rows.Add(r);
        }

        Selected = Rows.FirstOrDefault(r => r.Id == keep) ?? Rows.FirstOrDefault();
    }

    private static KeepRow Row(KeepAdvice a, int rank)
    {
        var verdict = a.Verdict switch { KeepVerdict.Keep => KeepText, KeepVerdict.Consider => ConsiderText, _ => GiveText };
        var best = a.BestGift is { } g
            ? $"{g.Recipient.Name} ({g.Recipient.NextText})"
            : a.InHouse ? "Nobody takes it now" : "On an adventure";
        var gifts = a.Gifts.Select(o => new GiftRow(o.Recipient.Name,
            o.Fits switch { true => "Yes", false => "No", null => "Unknown" }, o.Why, TakingText(o.Recipient),
            o.Recipient.Next is null ? "" : o.Recipient.NextText, o.Fits, ReferenceEquals(o, a.BestGift))).ToList();
        var pros = string.Join("; ", a.Reasons.Where(r => r.Kind == ReasonKind.Good).OrderByDescending(r => r.Strength).Take(2).Select(r => r.Brief));
        var cons = string.Join("; ", a.Reasons.Where(r => r.Kind == ReasonKind.Bad).OrderByDescending(r => r.Strength).Take(2).Select(r => r.Brief));
        var where = a.Cat.Whereabouts.Status == CatStatus.InHouse ? Formatting.Room(a.Cat.Whereabouts.Room) : "On adventure";
        return new KeepRow(a.Cat.Id, rank, a.Cat.Name, a.Verdict, verdict,
            a.Points.ToString("0.0", CultureInfo.CurrentCulture), where, best, pros, cons, a.Reasons, gifts, a.InHouse) { Sex = a.Cat.Record.Sex };
    }

    private static string TakingText(GiftRecipient r) => !r.TakesLivingCats
        ? "Collects dead cats himself"
        : r.Accepting switch { true => "Taking cats", false => "Not taking cats yet", null => "Not known from the save" };

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
