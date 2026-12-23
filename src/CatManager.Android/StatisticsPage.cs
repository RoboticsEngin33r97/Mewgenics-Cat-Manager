using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Skia;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace CatManager.Phone;

/// <summary>Colony Statistics: figures and charts in three parts, all following the filter at the top.</summary>
internal sealed class StatisticsPage : ContentPage
{
    private static readonly StatKind[] Stats = Enum.GetValues<StatKind>();
    private readonly PhoneSession _session;
    private readonly Picker _show = new() { Title = "Show", ItemsSource = new[] { "All cats", "Living here", "Dead", "Departed" }, SelectedIndex = 0 };
    private readonly Picker _sex = new() { Title = "Sex", ItemsSource = new[] { "Any sex", "Female", "Male", "Neutral" }, SelectedIndex = 0 };
    private readonly Picker _class = new() { Title = "Class" }, _from = new() { Title = "From generation" }, _to = new() { Title = "To generation" };
    private readonly Label _covered = Look.Label("", 13, Look.Muted);
    private readonly List<Button> _parts = [];
    private readonly VerticalStackLayout _body = new() { Spacing = 10, Padding = new Thickness(0, 4, 0, 32) };
    private readonly ScrollView _scroll;
    private List<string> _classes = [];
    private List<int> _generations = [];
    private ColonySheet? _sheet;
    private StatKind _stat = StatKind.Strength;
    private int _part, _turn;
    private bool _filling;

    public StatisticsPage(PhoneSession session)
    {
        _session = session;
        Title = "Statistics";
        BackgroundColor = Look.Back;
        foreach (var p in new[] { _show, _sex, _class, _from, _to })
        {
            p.FontSize = 13;
            p.SelectedIndexChanged += (_, _) =>
            {
                if (!_filling)
                {
                    _ = ComputeAsync();
                }
            };
        }

        var filters = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 10 };
        filters.Add(_show);
        filters.Add(_class, 1);
        filters.Add(_sex, 2);
        filters.Add(_from, 0, 1);
        filters.Add(_to, 1, 1);
        _covered.VerticalOptions = LayoutOptions.Center;
        filters.Add(_covered, 2, 1);

        var tabs = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
        foreach (var name in new[] { "Overview", "Genetics", "History" })
        {
            var at = _parts.Count;
            var b = new Button { Text = name, FontSize = 13, Padding = new Thickness(4, 0), BackgroundColor = Look.Card };
            b.Clicked += (_, _) =>
            {
                _part = at;
                Fill();
                _ = _scroll!.ScrollToAsync(0, 0, false);
            };
            _parts.Add(b);
            tabs.Add(b, at);
        }

        _scroll = new ScrollView { Content = _body };
        var grid = new Grid { Padding = new Thickness(12, 4, 12, 0), RowSpacing = 6, RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(filters);
        grid.Add(tabs, 0, 1);
        grid.Add(_scroll, 0, 2);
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
        base.OnDisappearing();
    }

    /// <summary>Offers the classes and generations of the colony, and keeps what was chosen when it is still there.</summary>
    private void Refresh()
    {
        var (oldClass, oldFrom, oldTo) = (Chosen(_class, _classes), Generation(_from), Generation(_to));
        _filling = true;
        var colony = _session.Cats?.Colony;
        var cats = colony?.Cats.Values.ToList() ?? [];
        string Name(string id) => colony?.Catalog.ClassName(id) ?? id;
        _classes = [.. cats.Select(c => c.Record.Collar).Distinct().OrderBy(Name, StringComparer.CurrentCultureIgnoreCase)];
        _generations = [.. cats.Select(c => c.Generation).OfType<int>().Distinct().Order()];
        _class.ItemsSource = _classes.Select(Name).Prepend("Any class").ToList();
        _from.ItemsSource = _generations.Select(g => $"From gen {g}").Prepend("From any gen").ToList();
        _to.ItemsSource = _generations.Select(g => $"To gen {g}").Prepend("To any gen").ToList();
        _class.SelectedIndex = oldClass is null ? 0 : _classes.IndexOf(oldClass) + 1;
        _from.SelectedIndex = oldFrom is { } f ? _generations.IndexOf(f) + 1 : 0;
        _to.SelectedIndex = oldTo is { } t ? _generations.IndexOf(t) + 1 : 0;
        _filling = false;
        _ = ComputeAsync();
    }

    private static string? Chosen(Picker picker, List<string> items) => picker.SelectedIndex > 0 ? items[picker.SelectedIndex - 1] : null;

    private int? Generation(Picker picker) => picker.SelectedIndex > 0 ? _generations[picker.SelectedIndex - 1] : null;

    private StatisticsFilter Filter() => new()
    {
        MinGeneration = Generation(_from),
        MaxGeneration = Generation(_to),
        Classes = Chosen(_class, _classes) is { } c ? new HashSet<string> { c } : null,
        Sexes = _sex.SelectedIndex switch { 1 => new HashSet<Sex> { Sex.Female }, 2 => new HashSet<Sex> { Sex.Male }, 3 => new HashSet<Sex> { Sex.Neutral }, _ => null },
        Statuses = _show.SelectedIndex switch
        {
            1 => new HashSet<CatStatus> { CatStatus.InHouse, CatStatus.OnAdventure },
            2 => new HashSet<CatStatus> { CatStatus.Dead },
            3 => new HashSet<CatStatus> { CatStatus.Departed },
            _ => null,
        },
    };

    private async Task ComputeAsync()
    {
        var turn = ++_turn;
        try
        {
            if (_session.Cats is not { Colony: { } colony, Planner: { } planner })
            {
                _sheet = null;
                Fill();
                return;
            }

            var (filter, stat) = (Filter(), _stat);
            var sheet = await Task.Run(() => ColonySheet.Of(colony, planner.Kinship, filter, stat));
            if (turn == _turn)
            {
                _sheet = sheet;
                Fill();
            }
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
            _body.Clear();
            _body.Add(Look.Label("Something went wrong: " + ex.Message, colour: Look.Bad));
        }
    }

    private void Fill()
    {
        for (var i = 0; i < _parts.Count; i++)
        {
            _parts[i].TextColor = i == _part ? Look.Accent : Look.Text;
            _parts[i].FontAttributes = i == _part ? FontAttributes.Bold : FontAttributes.None;
        }

        _body.Clear();
        _covered.Text = _sheet?.Covered ?? "";
        if (_sheet is not { } sheet)
        {
            _body.Add(Look.Label("There are no cats on the phone yet.", colour: Look.Muted));
            return;
        }

        var part = sheet.Parts[_part];
        var facts = new VerticalStackLayout { Spacing = 8 };
        foreach (var fact in part.Facts)
        {
            facts.Add(CatDetailPage.Fact(fact));
        }

        _body.Add(CatDetailPage.Card(facts));
        foreach (var chart in part.Charts)
        {
            _body.Add(CatDetailPage.Card(new ChartCard(chart, chart.Title == ColonySheet.StatChart ? StatPicker() : null)));
        }

        if (part.Unavailable.Count > 0)
        {
            _body.Add(CatDetailPage.Heading("Not in the save"));
            foreach (var u in part.Unavailable)
            {
                _body.Add(CatDetailPage.Card(new VerticalStackLayout { Spacing = 2, Children = { Look.Label(u.Name, bold: true), Look.Label(u.Reason, 13, Look.Muted) } }));
            }
        }
    }

    private Picker StatPicker()
    {
        var picker = new Picker { Title = "Stat", FontSize = 13, ItemsSource = Stats.Select(s => s.ToString()).ToList(), SelectedIndex = Array.IndexOf(Stats, _stat) };
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0 && Stats[picker.SelectedIndex] != _stat)
            {
                _stat = Stats[picker.SelectedIndex];
                _ = ComputeAsync();
            }
        };
        return picker;
    }

    /// <summary>A chart with its title. Tap a column or point for its value; "Numbers" writes them all out.</summary>
    private sealed partial class ChartCard : VerticalStackLayout
    {
        private readonly SKCanvasView _view = new();
        private readonly Label _value = Look.Label("", 13);
        private SheetChart _chart;
        private int? _chosen;

        public ChartCard(SheetChart chart, View? choice)
        {
            _chart = chart;
            Spacing = 6;
            var head = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
            var title = Look.Label(chart.Title, 16, bold: true);
            title.VerticalOptions = LayoutOptions.Center;
            head.Add(title);
            Add(head);
            Add(Look.Label(chart.Note, 12, Look.Muted));
            if (choice is not null)
            {
                Add(choice);
            }

            if (chart.Kind != SheetChartKind.Bars && chart.Points.Count > 0)
            {
                var numbers = new Button { Text = "Numbers", FontSize = 12, Padding = new Thickness(10, 0), HeightRequest = 40, BackgroundColor = Look.Back, TextColor = Look.Text };
                numbers.Clicked += (_, _) =>
                {
                    var drawn = _chart.Kind != SheetChartKind.Bars;
                    _chart = drawn ? chart with { Kind = SheetChartKind.Bars } : chart;
                    numbers.Text = drawn ? "Chart" : "Numbers";
                    _value.IsVisible = !drawn;
                    Redraw();
                };
                head.Add(numbers, 1);
                _value.Text = "Tap the chart to read a value.";
                _value.TextColor = Look.Muted;
                Add(_value);
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, e) =>
                {
                    if (_chart.Kind != SheetChartKind.Bars && e.GetPosition(_view) is { } at
                        && ChartDrawing.Hit(_chart, (float)_view.Width, new SkiaSharp.SKPoint((float)at.X, (float)at.Y)) is { } i)
                    {
                        _chosen = i;
                        _value.Text = _chart.Describe(_chart.Points[i]);
                        _value.TextColor = Look.Text;
                        _view.InvalidateSurface();
                    }
                };
                _view.GestureRecognizers.Add(tap);
            }

            SemanticProperties.SetDescription(_view, chart.Title + ". " + string.Join(", ", chart.Points.Select(chart.Describe)));
            _view.PaintSurface += Paint;
            Redraw();
            Add(_view);
        }

        private void Redraw()
        {
            _view.HeightRequest = ChartDrawing.Height(_chart);
            _view.InvalidateSurface();
        }

        private void Paint(object? sender, SKPaintSurfaceEventArgs e)
        {
            var canvas = e.Surface.Canvas;
            canvas.Clear();
            if (_view.Width > 0)
            {
                canvas.Scale(e.Info.Width / (float)_view.Width);
                ChartDrawing.Draw(canvas, (float)_view.Width, _chart, _chosen);
            }
        }
    }
}
