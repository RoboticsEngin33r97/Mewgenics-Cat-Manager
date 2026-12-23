using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Skia;
using CatManager.Sync;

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

/// <summary>The first page: every cat of the save, with its face.</summary>
internal sealed class CatListPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly Button _boss;
    private readonly Label _status = Look.Label("", 13, Look.Muted), _count = Look.Label("", 13, Look.Muted);
    private readonly ProgressBar _progress = new() { IsVisible = false };
    private readonly Entry _search = new() { Placeholder = "Search name, class, tag or note", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Picker _show = new() { Title = "Show", ItemsSource = new[] { "All cats", "Living here", "Dead or gone" }, SelectedIndex = 0 };
    private readonly Picker _sort = new() { Title = "Sort by", ItemsSource = new[] { "Name", "Class", "Level", "Stats", "Youngest" }, SelectedIndex = 0 };
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None, ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem };
    private readonly ToolbarItem _colours = new() { Text = "Own colours" };
    private readonly ToolbarItem _sync = new() { Text = "Sync" };
    private bool _opened, _navigating;
    private int _turn;
    private List<CatRow> _rows = [];

    public CatListPage(PhoneSession session)
    {
        _session = session;
        Title = "Cats";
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
        ToolbarItems.Add(_sync);
        ToolbarItems.Add(new ToolbarItem("Settings", null, async () => await GoAsync(new SettingsPage(session))));
        _sync.Clicked += async (_, _) => await session.SyncAsync();
        _search.TextChanged += (_, _) => SearchSoon();
        _show.SelectedIndexChanged += (_, _) => Fill();
        _sort.SelectedIndexChanged += (_, _) => Fill();
        _list.ItemTemplate = new DataTemplate(() => new CatRowView(row => _ = GoAsync(new CatDetailPage(_session, Shown, row.Cat.Id))));
        session.Changed += Describe;
        session.CatsChanged += Fill;
        session.NotesChanged += ShowNotes;
        App.LinkOffered += async () => await PairOfferedAsync();

        Button Go(string text, Func<Page> page)
        {
            var b = new Button { Text = text, BackgroundColor = Look.Card, TextColor = Look.Text, FontSize = 13, Padding = new Thickness(4, 0) };
            b.Clicked += async (_, _) => await GoAsync(page());
            return b;
        }

        var pages = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 6, RowSpacing = 6 };
        pages.Add(Go("Family tree", () => new TreePage(session, Shown, null)));
        pages.Add(Go("Breeding", () => new BreedingPage(session)), 1);
        pages.Add(Go("Best pairs", () => new RankingPage(session)), 2);
        pages.Add(Go("Statistics", () => new StatisticsPage(session)), 0, 1);
        pages.Add(Go("Team Builder", () => new TeamPage(session)), 1, 1);
        _boss = Go(BossSheet.Button(HouseBossSchedule.None), () => new BossPage(session));
        pages.Add(_boss, 2, 1);
        var pickers = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 10 };
        pickers.Add(_show);
        pickers.Add(_sort, 1);
        _count.VerticalOptions = LayoutOptions.Center;
        pickers.Add(_count, 2);
        var grid = new Grid { Padding = new Thickness(12, 4, 12, 0), RowSpacing = 4, RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(new VerticalStackLayout { _status, _progress });
        grid.Add(pages, 0, 1);
        grid.Add(_search, 0, 2);
        grid.Add(pickers, 0, 3);
        grid.Add(_list, 0, 4);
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

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_opened)
        {
            return;
        }

        _opened = true;
        await _session.OpenAsync();
        if (CrashReport.Take() is { } crash)
        {
            await DisplayAlertAsync("The app stopped unexpectedly last time", crash, "OK");
        }

        await PairOfferedAsync();
        if (_session.IsPaired)
        {
            await _session.SyncAsync();
        }
    }

    private void Describe()
    {
        _status.Text = _session.Status;
        _progress.IsVisible = _session.Progress is not null;
        _progress.Progress = _session.Progress ?? 0;
        _sync.IsEnabled = !_session.Busy && _session.IsPaired;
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
        var boss = _session.Cats?.Colony is { } open ? HouseBossSchedule.Read(open.Snapshot) : HouseBossSchedule.None;
        _boss.Text = BossSheet.Button(boss);
        _boss.TextColor = !boss.Announced ? Look.Text : boss.DaysLeft is <= 3 ? Look.Bad : Look.Accent;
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

    /// <summary>Any app or web page can open a link, so the user is asked before the phone takes a computer for its own.</summary>
    private async Task PairOfferedAsync()
    {
        if (_session.Cats is not null && App.TakeLink() is { } link)
        {
            await Pairing.OfferAsync(this, _session, link);
        }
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
