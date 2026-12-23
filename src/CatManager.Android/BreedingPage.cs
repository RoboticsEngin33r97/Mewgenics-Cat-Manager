using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>What the user last chose in the planner; kept while the app runs.</summary>
internal sealed class PairChoice
{
    public CatId? A { get; set; }
    public CatId? B { get; set; }

    /// <summary>Save id of the room; null when the Stimulation is entered by hand.</summary>
    public string? Room { get; set; }

    /// <summary>As typed. Empty means unknown, and then nothing is predicted.</summary>
    public string Stimulation { get; set; } = "";
    public int Target { get; set; } = 7;
}

/// <summary>The Breeding Planner: two cats and a room, and what a kitten can inherit.</summary>
internal sealed class BreedingPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly PairChoice _pair;
    private readonly ParentTile _a, _b;
    private readonly Picker _room = new() { Title = "Room" };
    private readonly Entry _stimulation = new() { Placeholder = "Stimulation", Keyboard = Keyboard.Numeric };
    private readonly Picker _target = new() { Title = "Target", ItemsSource = Enumerable.Range(1, 12).Select(n => $"≥ {n}").ToList() };
    private readonly VerticalStackLayout _result = new() { Spacing = 10 };
    private bool _filling;
    private int _turn;

    public BreedingPage(PhoneSession session)
    {
        _session = session;
        _pair = session.Pair;
        Title = "Breeding";
        BackgroundColor = Look.Back;
        _a = new ParentTile(() => Pick(first: true));
        _b = new ParentTile(() => Pick(first: false));
        _room.SelectedIndexChanged += (_, _) => RoomPicked();
        _stimulation.TextChanged += (_, _) => StimulationTyped();
        _target.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling)
            {
                _pair.Target = _target.SelectedIndex + 1;
                _ = PredictAsync(0);
            }
        };

        var parents = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 12 };
        parents.Add(_a);
        parents.Add(_b, 1);
        var numbers = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 12 };
        numbers.Add(Look.Label("Stimulation", 12, Look.Muted));
        numbers.Add(Look.Label("Show the chance of a stat", 12, Look.Muted), 1);
        numbers.Add(_stimulation, 0, 1);
        numbers.Add(_target, 1, 1);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = new Thickness(16, 8, 16, 32), Spacing = 10, Children = { parents, Look.Label("Room", 12, Look.Muted), _room, numbers, _result } },
        };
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
        base.OnDisappearing();
    }

    private async void Pick(bool first)
    {
        if (_session.Cats is { Planner: not null } cats && Navigation.NavigationStack is [.., var top] && top == this)
        {
            await Navigation.PushAsync(new PickCatPage(cats, first ? _pair.B : _pair.A, id =>
            {
                if (first)
                {
                    _pair.A = id;
                }
                else
                {
                    _pair.B = id;
                }


                _session.UseSharedRoom();
            }));
        }
    }

    /// <summary>Shows the choice; cats and rooms that are no longer in the save are let go.</summary>
    private void Refresh()
    {
        var (colony, planner) = (_session.Cats?.Colony, _session.Cats?.Planner);
        _filling = true;
        if (colony is not null)
        {
            _pair.A = _pair.A is { } a && colony.Cats.ContainsKey(a) ? a : null;
            _pair.B = _pair.B is { } b && colony.Cats.ContainsKey(b) ? b : null;
        }

        _a.Show(_pair.A is { } ia ? colony?.Cats.GetValueOrDefault(ia) : null, _session.Cats);
        _b.Show(_pair.B is { } ib ? colony?.Cats.GetValueOrDefault(ib) : null, _session.Cats);
        var rooms = planner?.Rooms ?? [];
        _room.ItemsSource = rooms.Select(PairPlanner.RoomText).Prepend("Enter Stimulation by hand").ToList();
        var at = rooms.Select((r, i) => (r, i)).FirstOrDefault(x => x.r.Room == _pair.Room);
        if (at.r is { } room)
        {
            _pair.Stimulation = room.Stimulation.ToString(CultureInfo.InvariantCulture); // furniture may have moved since
        }
        else
        {
            _pair.Room = null;
        }

        _room.SelectedIndex = at.r is null ? 0 : at.i + 1;
        _stimulation.Text = _pair.Stimulation;
        _target.SelectedIndex = _pair.Target - 1;
        _filling = false;
        _ = PredictAsync(0);
    }

    private void RoomPicked()
    {
        if (_filling || _session.Cats?.Planner is not { } planner || _room.SelectedIndex < 0)
        {
            return;
        }

        var room = _room.SelectedIndex == 0 ? null : planner.Rooms[_room.SelectedIndex - 1];
        _pair.Room = room?.Room;
        if (room is not null)
        {
            _pair.Stimulation = room.Stimulation.ToString(CultureInfo.InvariantCulture);
            _filling = true;
            _stimulation.Text = _pair.Stimulation;
            _filling = false;
        }

        _ = PredictAsync(0);
    }

    private void StimulationTyped()
    {
        if (_filling)
        {
            return;
        }

        _pair.Stimulation = _stimulation.Text ?? "";
        _pair.Room = null;
        _filling = true;
        _room.SelectedIndex = 0;
        _filling = false;
        _ = PredictAsync(300);
    }

    private async Task PredictAsync(int wait)
    {
        var turn = ++_turn;
        try
        {
            await Task.Delay(wait);
            if (turn != _turn)
            {
                return;
            }

            if (_session.Cats is not { Colony: { } colony, Planner: { } planner } cats)
            {
                Say("There are no cats on the phone yet.");
                return;
            }

            if (_pair.A is not { } ia || _pair.B is not { } ib || !colony.Cats.TryGetValue(ia, out var a) || !colony.Cats.TryGetValue(ib, out var b))
            {
                Say("Choose two cats.");
                return;
            }

            if (!int.TryParse(_pair.Stimulation.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stimulation))
            {
                Say($"{planner.InbreedingText(ia, ib)}\n\nChoose the room, or enter its Stimulation (the game's room overview shows it). It changes almost every chance, so nothing more is calculated until it is known.");
                return;
            }

            var room = planner.Rooms.FirstOrDefault(r => r.Room == _pair.Room);
            var target = _pair.Target;
            var sheet = await Task.Run(() => planner.Of(a, b, stimulation, room, target));
            if (turn == _turn)
            {
                Show(sheet, a, b, target, cats);
            }
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
            Say("Something went wrong: " + ex.Message);
        }
    }

    private void Say(string text)
    {
        _result.Clear();
        _result.Add(Look.Label(text, colour: Look.Muted));
    }

    private void Show(KittenSheet sheet, CatOverview a, CatOverview b, int target, PhoneCats cats)
    {
        _result.Clear();
        if (sheet.Warning is { } warning)
        {
            _result.Add(CatDetailPage.Card(Look.Label(warning, colour: Look.Bad)));
        }

        _result.Add(CatDetailPage.Heading("Stats"));
        var stats = new VerticalStackLayout { Spacing = 8 };
        stats.Add(Stats(sheet.Stats, a.Name, b.Name, target));
        stats.Add(Look.Label(sheet.Total, 13, Look.Muted));
        _result.Add(CatDetailPage.Card(stats));
        foreach (var section in sheet.Sections)
        {
            _result.Add(CatDetailPage.Heading(section.Title));
            if (section.Title == "The kitten")
            {
                var facts = new VerticalStackLayout { Spacing = 8 };
                foreach (var line in section.Lines)
                {
                    facts.Add(CatDetailPage.Fact(line));
                }

                _result.Add(CatDetailPage.Card(facts));
                continue;
            }

            foreach (var line in section.Lines)
            {
                _result.Add(section.Title == "About the figures" ? Look.Label(line.Title, 12, Look.Muted) : CatDetailPage.Card(CatDetailPage.Trait(line, cats, cats.LookOf(a.Record))));
            }
        }
    }

    /// <summary>Per stat: each parent's value with the chance that the kitten gets it, the expected value and the chance of the target.</summary>
    private static Grid Stats(IReadOnlyList<KittenStat> stats, string a, string b, int target)
    {
        var grid = new Grid { ColumnDefinitions = [new(new GridLength(2, GridUnitType.Star)), new(new GridLength(4, GridUnitType.Star)), new(new GridLength(4, GridUnitType.Star)), new(new GridLength(3, GridUnitType.Star)), new(new GridLength(3, GridUnitType.Star))], ColumnSpacing = 6, RowSpacing = 4 };
        void Row(int row, string[] cells, Color?[] colours)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var i = 0; i < cells.Length; i++)
            {
                var label = Look.Label(cells[i], 13, colours[i]);
                label.HorizontalTextAlignment = i == 0 ? TextAlignment.Start : TextAlignment.End;
                label.LineBreakMode = LineBreakMode.TailTruncation;
                grid.Add(label, i, row);
            }
        }

        Row(0, ["", a, b, "Mean", $"≥ {target}"], [.. Enumerable.Repeat(Look.Muted, 5)]);
        for (var i = 0; i < stats.Count; i++)
        {
            var s = stats[i];
            Row(i + 1, [s.Name, Value(s.A, s.ChanceA), Value(s.B, s.ChanceB), s.Expected, s.AtLeast],
                [null, s.A > s.B ? Look.Good : null, s.B > s.A ? Look.Good : null, null, null]);
        }

        return grid;

        static string Value(int value, string chance) => chance == "–" ? $"{value}" : $"{value} ({chance})";
    }

    /// <summary>A parent: face, name and class; tap to choose another.</summary>
    private sealed partial class ParentTile : Border
    {
        private readonly ArtView _face = new() { WidthRequest = 104, HeightRequest = 104, HorizontalOptions = LayoutOptions.Center };
        private readonly Label _name = Look.Label("", 16, bold: true), _about = Look.Label("", 12, Look.Muted);

        public ParentTile(Action tapped)
        {
            BackgroundColor = Look.Card;
            StrokeThickness = 0;
            Padding = 12;
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 };
            foreach (var l in new[] { _name, _about })
            {
                l.HorizontalTextAlignment = TextAlignment.Center;
                l.LineBreakMode = LineBreakMode.TailTruncation;
            }

            Content = new VerticalStackLayout { Spacing = 4, Children = { _face, _name, _about } };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => tapped();
            GestureRecognizers.Add(tap);
        }

        public void Show(CatOverview? cat, PhoneCats? cats)
        {
            _name.Text = cat is null ? "Choose a cat" : $"{Formatting.SexGlyph(cat.Record.Sex)} {cat.Name}";
            _about.Text = cat is null ? "Tap here" : Formatting.Status(cat.Whereabouts);
            _face.Show(cat is null ? null : cats?.Face(cat));
        }
    }
}
