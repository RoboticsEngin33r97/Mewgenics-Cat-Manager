using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>What the user ranks pairs by; kept while the app runs.</summary>
internal sealed class RankChoice
{
    /// <summary>Weights of <see cref="RankingGoals.Standard"/>, by title.</summary>
    public Dictionary<string, double> Weights { get; private set; } = RankingGoals.Standard.ToDictionary(o => o.Objective.Title, o => o.Objective.Weight);

    /// <summary>Index in <see cref="RankingGoals.Presets"/>; -1 for the user's own weights.</summary>
    public int Preset { get; set; }

    /// <summary>Label of a mutation, passive or ability to breed for (<see cref="RankingGoals.Traits"/>); null for none.</summary>
    public string? Trait { get; set; }

    /// <summary>As typed: for cats in different rooms. Empty leaves those pairs out.</summary>
    public string Stimulation { get; set; } = "";

    /// <summary>Grows with every change, so that a page knows whether its list is still right.</summary>
    public int Version { get; set; }

    public void Use(int preset)
    {
        Preset = preset;
        Weights = RankingGoals.Standard.ToDictionary(o => o.Objective.Title, o => RankingGoals.Presets[preset].Weights.GetValueOrDefault(o.Objective.Title));
        Version++;
    }

    public void Set(string title, double weight)
    {
        Weights[title] = weight;
        Preset = -1;
        Version++;
    }

    public List<PairObjective> Objectives(IReadOnlyList<(string Label, PairObjective Objective)> traits)
    {
        var all = RankingGoals.Standard.Select(o => o.Objective with { Weight = Weights[o.Objective.Title] }).Where(o => o.Weight > 0).ToList();
        all.AddRange(traits.Where(t => t.Label == Trait).Select(t => t.Objective with { Weight = RankingGoals.TraitWeight }));
        return all;
    }
}

/// <summary>Pair Ranking: the best pairs of the cats living here, under the user's weights. Tap one to see why and to open it in the planner.</summary>
internal sealed class RankingPage : ContentPage
{
    private const int Keep = 100;
    private readonly PhoneSession _session;
    private readonly RankChoice _choice;
    private readonly Picker _goal = new() { Title = "Goal" }, _trait = new() { Title = "Breed for a trait" };
    private readonly Entry _stimulation = new() { Placeholder = "Empty: leave out", Keyboard = Keyboard.Numeric };
    private readonly Label _summary = Look.Label("", 12, Look.Muted);
    private readonly ProgressBar _progress = new() { IsVisible = false };
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None };
    private IReadOnlyList<(string Label, PairObjective Objective)> _traits = [];
    private CancellationTokenSource? _running;
    private (ColonyModel? Colony, int Version, bool Colours) _shown;
    private bool _filling, _asking;

    public RankingPage(PhoneSession session)
    {
        _session = session;
        _choice = session.Ranking;
        Title = "Best pairs";
        BackgroundColor = Look.Back;
        ToolbarItems.Add(new ToolbarItem("Weights", null, async () =>
        {
            if (Navigation.NavigationStack is [.., var top] && top == this)
            {
                await Navigation.PushAsync(new WeightsPage(_choice));
            }
        }));
        _goal.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling && _goal.SelectedIndex >= 0 && _goal.SelectedIndex < RankingGoals.Presets.Count)
            {
                _choice.Use(_goal.SelectedIndex);
                ShowGoals();
                _ = RankAsync(0);
            }
        };
        _trait.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling && _trait.SelectedIndex >= 0)
            {
                _choice.Trait = _trait.SelectedIndex == 0 ? null : _traits[_trait.SelectedIndex - 1].Label;
                _choice.Version++;
                _ = RankAsync(0);
            }
        };
        _stimulation.TextChanged += (_, _) =>
        {
            if (!_filling)
            {
                _choice.Stimulation = _stimulation.Text ?? "";
                _choice.Version++;
                _ = RankAsync(500);
            }
        };
        _list.ItemTemplate = new DataTemplate(() => new PairRowView(row => _ = AskAsync(row)));

        var choices = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 12,
            RowDefinitions = [.. Enumerable.Range(0, 4).Select(_ => new RowDefinition(GridLength.Auto))],
        };
        choices.Add(Look.Label("Goal", 12, Look.Muted));
        choices.Add(Look.Label("Also breed for", 12, Look.Muted), 1);
        choices.Add(_goal, 0, 1);
        choices.Add(_trait, 1, 1);
        var says = Look.Label("Stimulation for cats in different rooms", 12, Look.Muted);
        says.VerticalOptions = LayoutOptions.Center;
        choices.Add(says, 0, 2);
        choices.Add(_stimulation, 1, 2);
        var grid = new Grid { Padding = new Thickness(12, 4, 12, 0), RowSpacing = 4, RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(choices);
        grid.Add(new VerticalStackLayout { _summary, _progress }, 0, 1);
        grid.Add(_list, 0, 2);
        Content = grid;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _session.CatsChanged += Refresh;
        Refresh();
    }

    protected override void OnDisappearing()
    {
        _session.CatsChanged -= Refresh;
        _running?.Cancel();
        base.OnDisappearing();
    }

    private void Refresh()
    {
        ShowGoals();
        if (_shown != Now)
        {
            _ = RankAsync(0);
        }
    }

    private (ColonyModel?, int, bool) Now => (_session.Cats?.Colony, _choice.Version, _session.Cats?.ClassColours == true);

    private void ShowGoals()
    {
        _filling = true;
        var own = _choice.Preset < 0;
        _goal.ItemsSource = RankingGoals.Presets.Select(p => p.Name).Concat(own ? ["My weights"] : Array.Empty<string>()).ToList();
        _goal.SelectedIndex = own ? RankingGoals.Presets.Count : _choice.Preset;
        _traits = _session.Cats?.Colony is { } colony ? RankingGoals.Traits(colony) : [];
        _trait.ItemsSource = _traits.Select(t => t.Label).Prepend("Nothing special").ToList();
        var at = _traits.Select((t, i) => (t.Label, i)).FirstOrDefault(t => t.Label == _choice.Trait);
        _choice.Trait = at.Label;
        _trait.SelectedIndex = at.Label is null ? 0 : at.i + 1;
        _stimulation.Text = _choice.Stimulation;
        _filling = false;
    }

    private async Task RankAsync(int wait)
    {
        _running?.Cancel();
        using var mine = new CancellationTokenSource();
        _running = mine;
        try
        {
            await Task.Delay(wait, mine.Token);
            if (_session.Cats is not { Planner: { } planner } cats)
            {
                Say("There are no cats on the phone yet.");
                return;
            }

            int? fallback = null;
            if (_choice.Stimulation.Trim() is { Length: > 0 } typed)
            {
                if (!int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s))
                {
                    Say("The Stimulation must be a whole number, or empty.");
                    return;
                }

                fallback = s;
            }

            var objectives = _choice.Objectives(_traits);
            if (objectives.Count == 0)
            {
                Say("Give at least one goal a weight above 0.");
                return;
            }

            var now = Now;
            _summary.Text = "Comparing pairs…";
            _progress.Progress = 0;
            _progress.IsVisible = true;
            var progress = new Progress<double>(p =>
            {
                if (_running == mine)
                {
                    _progress.Progress = p;
                }
            });
            var result = await Task.Run(() => planner.Rank(objectives, fallback, Keep, progress, mine.Token));
            if (_running != mine || result.Cancelled)
            {
                return; // the choices have changed, or the user has left
            }

            _shown = now;
            _list.ItemsSource = result.Pairs.Select((p, i) => new PairRow(i + 1, p, cats)).ToList();
            _summary.Text = PairPlanner.Summary(result);
            _progress.IsVisible = false;
        }
        catch (OperationCanceledException)
        {
            // a later choice took over
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
            Say("Something went wrong: " + ex.Message);
        }
        finally
        {
            if (_running == mine)
            {
                _running = null;
            }
        }
    }

    private void Say(string text)
    {
        _shown = default;
        _list.ItemsSource = null;
        _summary.Text = text;
        _progress.IsVisible = false;
    }

    private async Task AskAsync(PairRow row)
    {
        if (_asking)
        {
            return; // a double tap
        }

        _asking = true;
        var pair = row.Pair;
        if (await DisplayAlertAsync($"{pair.A.Name} and {pair.B.Name}: {row.Score} points", PairPlanner.Why(pair), "Open in planner", "Close"))
        {
            _session.PlanPair(pair.A.Id, pair.B.Id, pair.Stimulation);
            await Navigation.PushAsync(new BreedingPage(_session));
        }

        _asking = false;
    }

    private sealed record PairRow(int Rank, RankedPair Pair, PhoneCats From)
    {
        public string Score => Pair.Score.ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>A pair: both faces, names, points and the main figures.</summary>
    private sealed partial class PairRowView : Grid
    {
        private readonly ArtView _a = new() { WidthRequest = 52, HeightRequest = 52 }, _b = new() { WidthRequest = 52, HeightRequest = 52 };
        private readonly Label _names = Look.Label("", 15, bold: true), _facts = Look.Label("", 12, Look.Muted), _score = Look.Label("", 16, Look.Accent, bold: true);

        public PairRowView(Action<PairRow> tapped)
        {
            ColumnDefinitions = [new(new GridLength(52)), new(new GridLength(52)), new(GridLength.Star), new(GridLength.Auto)];
            ColumnSpacing = 8;
            Padding = new Thickness(0, 6);
            _names.LineBreakMode = LineBreakMode.TailTruncation;
            _score.VerticalOptions = LayoutOptions.Center;
            this.Add(_a);
            this.Add(_b, 1);
            this.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2, Children = { _names, _facts } }, 2);
            this.Add(_score, 3);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                if (BindingContext is PairRow row)
                {
                    tapped(row);
                }
            };
            GestureRecognizers.Add(tap);
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not PairRow row)
            {
                _a.Show(null);
                _b.Show(null);
                return;
            }

            _names.Text = $"{row.Rank}. {Name(row.Pair.A)} × {Name(row.Pair.B)}";
            _facts.Text = PairPlanner.Facts(row.Pair);
            _score.Text = row.Score;
            _a.Show(row.From.Face(row.Pair.A));
            _b.Show(row.From.Face(row.Pair.B));
        }

        private static string Name(CatOverview c) => $"{Formatting.SexGlyph(c.Record.Sex)} {c.Name}";
    }
}

/// <summary>How much each goal counts, 0 to 100.</summary>
internal sealed class WeightsPage : ContentPage
{
    public WeightsPage(RankChoice choice)
    {
        Title = "Weights";
        BackgroundColor = Look.Back;
        var rows = new VerticalStackLayout { Padding = new Thickness(16, 8, 16, 32), Spacing = 4 };
        rows.Add(Look.Label("How much each goal counts. 0 leaves it out. For inbreeding, disorders and birth defects, lower is better.", 13, Look.Muted));
        foreach (var group in RankingGoals.Standard.GroupBy(o => o.Group))
        {
            rows.Add(CatDetailPage.Heading(group.Key));
            foreach (var title in group.Select(o => o.Objective.Title))
            {
                var says = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
                var value = Look.Label($"{choice.Weights[title]:0}", bold: true);
                says.Add(Look.Label(title));
                says.Add(value, 1);
                var slider = new Slider { Maximum = 100, Value = choice.Weights[title] };
                SemanticProperties.SetDescription(slider, title);
                slider.ValueChanged += (_, e) =>
                {
                    var weight = Math.Round(e.NewValue);
                    value.Text = $"{weight:0}";
                    if (weight != choice.Weights[title])
                    {
                        choice.Set(title, weight);
                    }
                };
                rows.Add(says);
                rows.Add(slider);
            }
        }

        Content = new ScrollView { Content = rows };
    }
}
