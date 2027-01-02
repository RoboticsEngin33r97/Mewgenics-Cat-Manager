using CatManager.Core.Colony;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>One row of the list. Only the name changes while it is shown: it carries the star.</summary>
internal sealed class CatRow(CatOverview cat, string about, string stats, PhoneCats from) : BindableObject
{
    public static readonly BindableProperty NameProperty = BindableProperty.Create(nameof(Name), typeof(string), typeof(CatRow), "");

    public CatOverview Cat { get; } = cat;
    public string About { get; } = about;
    public string Stats { get; } = stats;
    public PhoneCats From { get; } = from;

    public string Name
    {
        get => (string)GetValue(NameProperty);
        private set => SetValue(NameProperty, value);
    }

    public void ShowNotes() => Name = $"{Formatting.SexGlyph(Cat.Record.Sex)} {Cat.Name}{(From.Notes(Cat.Id).Favorite ? " ★" : "")}";
}

/// <summary>My Cats: every cat of the save, with its face. The living ones first shown.</summary>
internal sealed class CatListPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly Label _count = Look.Label("", 13, Look.Muted);
    private readonly Entry _search = new() { Placeholder = "Search name, class, tag or note", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Picker _show = new() { Title = "Show", ItemsSource = new[] { "All cats", "Living here", "Dead or gone" }, SelectedIndex = 1 };
    private readonly Picker _sort = new() { Title = "Sort by", ItemsSource = new[] { "Name", "Class", "Level", "Stats", "Youngest" }, SelectedIndex = 0 };
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None, ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem };
    private readonly ToolbarItem _colours = new() { Text = "Own colours" };
    private bool _opened, _navigating;
    private int _turn;
    private List<CatRow> _rows = [];

    public CatListPage(PhoneSession session)
    {
        _session = session;
        Title = "My cats";
        BackgroundColor = Look.Back;
        ToolbarItems.Add(_colours);
        _colours.Clicked += (_, _) =>
        {
            if (session.Cats is { } cats)
            {
                cats.ClassColours = !cats.ClassColours;
                Fill();
            }
        };
        _search.TextChanged += (_, _) => SearchSoon();
        _show.SelectedIndexChanged += (_, _) => Fill();
        _sort.SelectedIndexChanged += (_, _) => Fill();
        _list.ItemTemplate = new DataTemplate(() => new CatRowView(row => _ = GoAsync(new CatDetailPage(_session, Shown, row.Cat.Id))));

        var pickers = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 10 };
        pickers.Add(_show);
        pickers.Add(_sort, 1);
        _count.VerticalOptions = LayoutOptions.Center;
        pickers.Add(_count, 2);
        var grid = new Grid { Padding = new Thickness(12, 4, 12, 0), RowSpacing = 4, RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(_search);
        grid.Add(pickers, 0, 1);
        grid.Add(_list, 0, 2);
        Content = grid;
    }

    private IReadOnlyList<CatOverview> Shown { get; set; } = [];

    private async Task GoAsync(Page page)
    {
        if (_navigating)
        {
            return; // a double tap
        }

        _navigating = true;
        await Navigation.PushAsync(page);
        _navigating = false;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _session.CatsChanged += Fill;
        _session.NotesChanged += ShowNotes;
        if (!_opened)
        {
            _opened = true;
            Fill();
            return;
        }

        ShowNotes(); // back from a cat: the list keeps its place unless the cats are others now
    }

    protected override void OnDisappearing()
    {
        _session.CatsChanged -= Fill;
        _session.NotesChanged -= ShowNotes;
        base.OnDisappearing();
    }

    private async void SearchSoon()
    {
        var turn = ++_turn;
        await Task.Delay(200);
        if (turn == _turn)
        {
            Fill();
        }
    }

    private void Fill()
    {
        if (_session.Cats is not { Colony: { } colony } cats)
        {
            Shown = [];
            _list.ItemsSource = null;
            _count.Text = "";
            return;
        }

        _colours.Text = cats.ClassColours ? "Class colours" : "Own colours";
        Shown = Arrange(colony, cats);
        _list.ItemsSource = _rows = [.. Shown.Select(c => Row(c, colony, cats))];
        _count.Text = $"{Shown.Count} of {colony.Cats.Count}";
    }

    private IReadOnlyList<CatOverview> Arrange(ColonyModel colony, PhoneCats cats) =>
        CatList.Arrange(colony, _search.Text, (CatListShow)_show.SelectedIndex, (CatListSort)_sort.SelectedIndex, c =>
        {
            var n = cats.Notes(c.Id);
            return string.Join(' ', n.Tags) + " " + n.Note;
        });

    /// <summary>New notes: the same rows stay, so the list keeps its place, unless the search now finds other cats.</summary>
    private void ShowNotes()
    {
        if (_session.Cats is not { Colony: { } colony } cats || !Arrange(colony, cats).SequenceEqual(Shown))
        {
            Fill();
            return;
        }

        foreach (var row in _rows)
        {
            row.ShowNotes();
        }
    }

    /// <param name="about">The second line; null for class, level and place.</param>
    internal static CatRow Row(CatOverview c, ColonyModel colony, PhoneCats cats, string? about = null)
    {
        var h = c.Record.Stats.Heritable;
        var row = new CatRow(c,
            about ?? $"{colony.Catalog.ClassName(c.Record.Collar) ?? c.Record.Collar} · level {c.Record.Level} · {Formatting.Status(c.Whereabouts)}",
            string.Join("  ", Enum.GetValues<Core.Models.StatKind>().Select(k => $"{Formatting.StatShort(k)} {h[k]}")), cats);
        row.ShowNotes();
        return row;
    }

    /// <summary>A row: face, name, class and place, stats. Reused by the list while scrolling.</summary>
    internal sealed partial class CatRowView : Grid
    {
        private readonly ArtView _face = new() { WidthRequest = 64, HeightRequest = 64 };
        private readonly Label _name = Look.Label("", 17, bold: true), _about = Look.Label("", 13, Look.Muted), _stats = Look.Label("", 11, Look.Muted);

        public CatRowView(Action<CatRow> tapped)
        {
            ColumnDefinitions = [new(new GridLength(64)), new(GridLength.Star)];
            ColumnSpacing = 12;
            Padding = new Thickness(0, 6);
            _name.SetBinding(Label.TextProperty, static (CatRow row) => row.Name);
            _name.LineBreakMode = _about.LineBreakMode = _stats.LineBreakMode = LineBreakMode.TailTruncation;
            this.Add(_face);
            this.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2, Children = { _name, _about, _stats } }, 1);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                if (BindingContext is CatRow row)
                {
                    tapped(row);
                }
            };
            GestureRecognizers.Add(tap);
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not CatRow row)
            {
                _face.Show(null);
                return;
            }

            (_about.Text, _stats.Text) = (row.About, row.Stats);
            Opacity = CatList.IsHere(row.Cat) ? 1 : 0.55;
            _face.Show(row.From.Face(row.Cat));
        }
    }
}
