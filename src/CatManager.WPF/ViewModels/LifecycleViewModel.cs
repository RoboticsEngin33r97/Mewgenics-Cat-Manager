using System.Collections.ObjectModel;
using System.Windows.Media;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>A cat in the life cycle list.</summary>
public sealed partial class LifeCatChoice(CatId id, string name, string summary, CatStatus status = CatStatus.Unknown) : ObservableObject
{
    public CatId Id { get; } = id;
    public CatStatus Status { get; } = status;
    public string Name { get; } = name;
    public string Summary { get; } = summary;

    [ObservableProperty] public partial ImageSource? Portrait { get; set; }
}

/// <summary>Another cat an event involves (a parent, partner or kitten), as a clickable chip.</summary>
public sealed partial class LifeCatLink(CatId id, string name) : ObservableObject
{
    public CatId Id { get; } = id;
    public string Name { get; } = name;

    [ObservableProperty] public partial ImageSource? Portrait { get; set; }
}

/// <summary>One step of the timeline.</summary>
public sealed record LifeEventRow(LifeEventKind Kind, string DayText, string Title, string Detail, string Glyph, IReadOnlyList<LifeCatLink> Cats, bool IsLast)
{
    public bool HasCats => Cats.Count > 0;
    public bool Undated => DayText.Length == 0;
}

/// <summary>
/// Life cycle: a cat's life from birth (or arrival) to now or its end, as far as the save records it, and the lifelines
/// of the whole colony.
/// </summary>
public sealed partial class LifecycleViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly PortraitService _portraits;
    private List<LifeCatChoice> _all = [];
    private int _generation;

    public LifecycleViewModel(ColonyService colony, PortraitService portraits)
    {
        _colony = colony;
        _portraits = portraits;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Reload();
            }
        };
        Reload();
    }

    /// <summary>Raised to open a cat in Cat Details.</summary>
    public event EventHandler<CatId>? DetailsRequested;

    public ObservableCollection<LifeCatChoice> Cats { get; } = [];
    public ObservableCollection<LifeEventRow> Events { get; } = [];

    [ObservableProperty] public partial IReadOnlyList<Lifeline> Lifelines { get; private set; } = [];
    [ObservableProperty] public partial long? Today { get; private set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial LifeCatChoice? Selected { get; set; }
    [ObservableProperty] public partial CatId? SelectedId { get; set; }
    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Summary { get; private set; } = "";
    [ObservableProperty] public partial CatAppearance? Appearance { get; private set; }
    [ObservableProperty] public partial CatAppearance? LiveAppearance { get; private set; }
    [ObservableProperty] public partial ImageSource? Picture { get; private set; }
    [ObservableProperty] public partial string ColonySummary { get; private set; } = "";

    public bool HasCat => SelectedId is not null;

    /// <summary>Show one cat's life (from other pages).</summary>
    public void ShowCat(CatId id)
    {
        Search = "";
        Selected = Cats.FirstOrDefault(c => c.Id == id);
    }

    partial void OnSearchChanged(string value) => Filter();

    partial void OnSelectedChanged(LifeCatChoice? value)
    {
        if (value is not null && value.Id != SelectedId)
        {
            SelectedId = value.Id;
        }
    }

    partial void OnSelectedIdChanged(CatId? value)
    {
        if (value is { } id && Selected?.Id != id)
        {
            Selected = _all.FirstOrDefault(c => c.Id == id);
        }

        OnPropertyChanged(nameof(HasCat));
        _ = ShowLifeAsync(value);
    }

    [RelayCommand]
    private void Pick(CatId id) => SelectedId = id;

    [RelayCommand]
    private void OpenDetails()
    {
        if (SelectedId is { } id)
        {
            DetailsRequested?.Invoke(this, id);
        }
    }

    private void Reload()
    {
        var colony = _colony.Colony;
        Today = colony?.Snapshot.CurrentDay;
        Lifelines = colony is null ? [] : Lifecycle.Lifelines(colony);
        _all = [.. Lifelines.Select(l => new LifeCatChoice(l.Cat, l.Name, ChoiceSummary(colony!, l), l.Status))];
        ColonySummary = colony is null ? "" : ColonyText(Lifelines, Today);
        Filter();
        var keep = SelectedId;
        SelectedId = null;
        SelectedId = keep is { } k && colony?.Cats.ContainsKey(k) == true ? k : _all.LastOrDefault(c => colony!.Cats[c.Id].Whereabouts.Status == CatStatus.InHouse)?.Id ?? _all.FirstOrDefault()?.Id;
        _ = LoadPortraitsAsync(_all);
    }

    private void Filter()
    {
        Cats.Clear();
        foreach (var c in _all.Where(c => Search.Length == 0 || c.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase)))
        {
            Cats.Add(c);
        }
    }

    private async Task LoadPortraitsAsync(IReadOnlyList<LifeCatChoice> cats)
    {
        var colony = _colony.Colony;
        if (colony is null)
        {
            return;
        }

        foreach (var c in cats)
        {
            if (colony.Cats.TryGetValue(c.Id, out var cat))
            {
                c.Portrait = await _portraits.GetAsync(cat, wholeBody: false);
            }
        }
    }

    private async Task ShowLifeAsync(CatId? id)
    {
        var generation = ++_generation;
        Events.Clear();
        var colony = _colony.Colony;
        if (id is null || colony is null || !colony.Cats.TryGetValue(id.Value, out var cat))
        {
            Title = Summary = "";
            Appearance = LiveAppearance = null;
            Picture = null;
            return;
        }

        var life = Lifecycle.Of(colony, id.Value);
        Title = cat.Name;
        Summary = LifeSummary(life);
        Appearance = CatColours.Of(cat.Record);
        LiveAppearance = cat.Whereabouts.Status is CatStatus.Dead ? null : Appearance;
        var links = new List<LifeCatLink>();
        for (var i = 0; i < life.Events.Count; i++)
        {
            var e = life.Events[i];
            var cats = e.Cats.Select(c => new LifeCatLink(c, colony.Cats.TryGetValue(c, out var o) ? o.Name : $"#{c.Value}")).ToList();
            links.AddRange(cats);
            Events.Add(new LifeEventRow(e.Kind, e.Day is { } d ? $"Day {d}" : "", e.Title, e.Detail, Glyph(e.Kind), cats, i == life.Events.Count - 1));
        }

        Picture = await _portraits.GetAsync(cat, wholeBody: true);
        foreach (var link in links)
        {
            if (generation != _generation)
            {
                return;
            }

            if (colony.Cats.TryGetValue(link.Id, out var other))
            {
                link.Portrait = await _portraits.GetAsync(other, wholeBody: false);
            }
        }
    }

    private static string Glyph(LifeEventKind kind) => kind switch
    {
        LifeEventKind.Born => "",       // heart-ish start
        LifeEventKind.Litter => "",     // people
        LifeEventKind.Class => "",      // star
        LifeEventKind.Adventure => "",  // map pin
        LifeEventKind.Injury => "",     // health
        LifeEventKind.Alive => "",      // home
        LifeEventKind.Died => "",       // cross
        LifeEventKind.Departed => "",   // forward
        _ => "",                        // unknown
    };

    private static string LifeSummary(CatLife life)
    {
        var start = $"Born day {life.Born}";
        return life.Status switch
        {
            CatStatus.InHouse or CatStatus.OnAdventure => $"{start}, alive on day {life.End} ({life.Days} days old).",
            _ when life.EndKnown => $"{start}, gone on day {life.End}: {life.Days} days.",
            _ => $"{start}. Its life ended, but the save does not record the day.",
        };
    }

    private static string ChoiceSummary(ColonyModel colony, Lifeline l)
    {
        var status = colony.Cats[l.Cat].Whereabouts.Status switch
        {
            CatStatus.InHouse => "alive",
            CatStatus.OnAdventure => "on an expedition",
            CatStatus.Dead => "dead",
            CatStatus.Departed => "given away",
            _ => "gone",
        };
        return $"Day {l.Born} · {status}";
    }

    private static string ColonyText(IReadOnlyList<Lifeline> lines, long? today)
    {
        if (lines.Count == 0)
        {
            return "";
        }

        var alive = lines.Count(l => l.Status is CatStatus.InHouse or CatStatus.OnAdventure);
        var known = lines.Where(l => l.Status is not (CatStatus.InHouse or CatStatus.OnAdventure) && l.End is not null).ToList();
        var lived = known.Count == 0 ? "" : $" Of the {lines.Count - alive} gone, {known.Count} have a recorded last day (average {known.Average(l => (double)(l.End!.Value - l.Born)):0.#} days).";
        return $"{lines.Count} cats from day {lines.Min(l => l.Born)} to day {today?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"}; {alive} alive.{lived}";
    }
}
