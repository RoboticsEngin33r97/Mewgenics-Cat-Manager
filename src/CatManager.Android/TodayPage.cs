using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>What the user chose for the Today page; remembered on this phone only, as the team's choices are.</summary>
internal static class TodayChoice
{
    public static GoalKind Kind
    {
        get => Enum.IsDefined((GoalKind)Preferences.Default.Get("Goal", 0)) ? (GoalKind)Preferences.Default.Get("Goal", 0) : GoalKind.Strong;
        set => Preferences.Default.Set("Goal", (int)value);
    }

    /// <summary>Ids of the wanted classes.</summary>
    public static IReadOnlyList<string> Classes
    {
        get => Preferences.Default.Get<string?>("WantedClasses", null) is { } ids ? ids.Split(',', StringSplitOptions.RemoveEmptyEntries) : BreedingGoal.DefaultClasses;
        set => Preferences.Default.Set("WantedClasses", string.Join(',', value));
    }

    /// <summary>Null for four to a room.</summary>
    public static int? CatsToKeep
    {
        get => Preferences.Default.Get("CatsToKeep", 0) is > 0 and var n ? n : null;
        set => Preferences.Default.Set("CatsToKeep", value ?? 0);
    }

    public static bool ShowAdvanced
    {
        get => Preferences.Default.Get(nameof(ShowAdvanced), false);
        set => Preferences.Default.Set(nameof(ShowAdvanced), value);
    }

    public static BreedingGoal Goal(IGameCatalog catalog) => BreedingGoal.Of(catalog, Kind, Classes);

    public static DayWishes Wishes(IGameCatalog catalog)
    {
        var team = TeamChoice.Wishes;
        return new DayWishes(team.Classes, catalog.Difficulties.FirstOrDefault(d => d.Level == team.Difficulty), team.LeaveBreeders, CatsToKeep, team.WeighAbilities) { Goal = Goal(catalog) };
    }

    /// <summary>Equal keys give equal advice.</summary>
    public static string Key
    {
        get
        {
            var team = TeamChoice.Wishes;
            return $"{Kind}|{string.Join(',', Classes)}|{CatsToKeep}|{(team.Classes is { } c ? string.Join(',', c) : "basic")}|{team.Difficulty}|{team.LeaveBreeders}|{team.WeighAbilities}";
        }
    }
}

/// <summary>The first page: the day's advice, one line for each cat, as on the desktop (<see cref="TodaySheet"/>).</summary>
internal sealed class TodayPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly Label _status = Look.Label("", 13, Look.Muted);
    private readonly ProgressBar _progress = new() { IsVisible = false };
    private readonly ToolbarItem _sync = new() { Text = "Sync" };
    private readonly Grid _pages = new() { ColumnSpacing = 6, RowSpacing = 6, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)] };
    private readonly VerticalStackLayout _plan = new() { Spacing = 10 };
    private readonly HashSet<CatId> _open = [];
    private bool _opened, _navigating;
    private int _turn;
    private string _shownFor = "";

    public TodayPage(PhoneSession session)
    {
        _session = session;
        Title = "Today";
        BackgroundColor = Look.Back;
        ToolbarItems.Add(_sync);
        _sync.Clicked += async (_, _) => await session.SyncAsync();
        ToolbarItems.Add(new ToolbarItem("Settings", null, () => _ = GoAsync(() => new SettingsPage(session))));
        session.Changed += Describe;
        session.CatsChanged += Refresh;
        session.NotesChanged += Refresh; // favourites are always kept
        App.LinkOffered += async () => await PairOfferedAsync();
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = new Thickness(12, 8, 12, 32), Spacing = 10, Children = { _status, _progress, _pages, _plan } },
        };
        ShowPages();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ShowPages();
        if (_opened)
        {
            if (_shownFor != TodayChoice.Key)
            {
                Refresh();
            }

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

    /// <summary>The ways to the other pages; the advanced ones only when the user wants them.</summary>
    private void ShowPages()
    {
        _pages.Clear();
        void Go(string text, Func<Page> page, Color? colour = null)
        {
            var at = _pages.Count;
            var b = new Button { Text = text, BackgroundColor = Look.Card, TextColor = colour ?? Look.Text, FontSize = 13, Padding = new Thickness(4, 0) };
            b.Clicked += (_, _) => _ = GoAsync(page);
            _pages.Add(b, at % 3, at / 3);
        }

        IReadOnlyList<CatOverview> Living() => _session.Cats?.Colony is { } c ? CatList.Arrange(c, null, CatListShow.Living, CatListSort.Name) : [];
        _pages.RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)];
        Go("My cats", () => new CatListPage(_session));
        Go("Family tree", () => new TreePage(_session, Living(), null));
        Go("My goal", () => new GoalPage(_session));
        if (!TodayChoice.ShowAdvanced)
        {
            return;
        }

        var boss = _session.Cats?.Colony is { } open ? HouseBossSchedule.Read(open.Snapshot) : HouseBossSchedule.None;
        Go("Breeding", () => new BreedingPage(_session));
        Go("Best pairs", () => new RankingPage(_session));
        Go("Statistics", () => new StatisticsPage(_session));
        Go("Team Builder", () => new TeamPage(_session));
        Go(BossSheet.Button(boss), () => new BossPage(_session), !boss.Announced ? null : boss.DaysLeft is <= 3 ? Look.Bad : Look.Accent);
    }

    private void Describe()
    {
        _status.Text = _session.Status;
        _status.IsVisible = _status.Text.Length > 0;
        _progress.IsVisible = _session.Progress is not null;
        _progress.Progress = _session.Progress ?? 0;
        _sync.IsEnabled = !_session.Busy && _session.IsPaired;
    }

    private void Refresh() => _ = PlanAsync();

    private async Task PlanAsync()
    {
        var turn = ++_turn;
        try
        {
            ShowPages();
            _shownFor = TodayChoice.Key;
            if (_session.Cats is not { Colony: { } colony, Planner: { } planner } cats)
            {
                Title = "Today";
                _plan.Clear();
                return;
            }

            var wishes = TodayChoice.Wishes(colony.Catalog);
            var favourites = colony.Cats.Keys.Where(id => cats.Notes(id).Favorite).ToHashSet();
            var sheet = await Task.Run(() => TodaySheet.Of(colony, planner.Kinship, favourites.Contains, wishes));
            if (turn == _turn)
            {
                Fill(sheet, cats);
            }
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
            _plan.Clear();
        }
    }

    private void Fill(TodaySheet sheet, PhoneCats cats)
    {
        Title = sheet.Title;
        _plan.Clear();
        _plan.Add(Look.Label(string.Join("  ·  ", sheet.Status), 13, Look.Muted));
        _plan.Add(CatDetailPage.Card(new VerticalStackLayout
        {
            Spacing = 4,
            Children = { Look.Label(sheet.Headline.Title, 19, sheet.Headline.Urgent ? Look.Bad : Look.Accent, bold: true), Look.Label(sheet.Headline.Text, 15) },
        }));

        var goal = CatDetailPage.Card(Look.Label(sheet.GoalText, 13));
        Tapped(goal, () => _ = GoAsync(() => new GoalPage(_session)));
        _plan.Add(goal);
        if (sheet.Progress.Length > 0)
        {
            _plan.Add(Look.Label(sheet.Progress));
        }

        foreach (var part in sheet.Parts)
        {
            _plan.Add(CatDetailPage.Heading(part.Title));
            if (part.Note.Length > 0)
            {
                _plan.Add(Look.Label(part.Note, 13, part.IsWarning ? Look.Accent : Look.Muted));
            }

            IReadOnlyList<CatOverview> together = [.. part.Cats.Select(c => c.Cat)];
            foreach (var cat in part.Cats)
            {
                _plan.Add(Cat(cat, together, cats));
            }
        }
    }

    /// <summary>A cat: face, name, stats and the advice. A tap shows why.</summary>
    private Border Cat(CatAdvice a, IReadOnlyList<CatOverview> together, PhoneCats cats)
    {
        var face = new ArtView { WidthRequest = 52, HeightRequest = 52 };
        face.Show(cats.Face(a.Cat));
        var name = Look.Label($"{Formatting.SexGlyph(a.Cat.Record.Sex)} {a.Cat.Name}{(cats.Notes(a.Cat.Id).Favorite ? " ★" : "")}", 16, bold: true);
        name.LineBreakMode = LineBreakMode.TailTruncation;
        var title = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 1, Children = { name } };
        if (a.Label is { } label)
        {
            title.Add(Look.Label(label, 12, Look.Accent));
        }

        var head = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 10 };
        head.Add(face);
        head.Add(title, 1);

        var why = new VerticalStackLayout { Spacing = 8, IsVisible = _open.Contains(a.Cat.Id) };
        var built = false;
        void Build()
        {
            if (built)
            {
                return;
            }

            built = true;
            foreach (var r in a.Keep.Reasons)
            {
                why.Add(MemberCard.Reason(r.Kind, r.Brief, r.Text));
            }

            if (TodaySheet.Partners(a) is { Length: > 0 } partners)
            {
                why.Add(Look.Label(partners, 13));
            }

            var open = new Button { Text = "Open the cat", FontSize = 13, Padding = new Thickness(14, 0), HeightRequest = 44, HorizontalOptions = LayoutOptions.Start, BackgroundColor = Look.Back, TextColor = Look.Text };
            open.Clicked += (_, _) => _ = GoAsync(() => new CatDetailPage(_session, together, a.Cat.Id));
            why.Add(open);
        }

        if (why.IsVisible)
        {
            Build();
        }

        var card = CatDetailPage.Card(new VerticalStackLayout { Spacing = 8, Children = { head, Stats(a), Look.Label(a.Advice, 15), why } });
        SemanticProperties.SetHint(card, "Tap to see why");
        Tapped(card, () =>
        {
            Build();
            why.IsVisible = !why.IsVisible;
            _ = why.IsVisible ? _open.Add(a.Cat.Id) : _open.Remove(a.Cat.Id);
        });
        return card;
    }

    private static Grid Stats(CatAdvice a)
    {
        var cells = Enum.GetValues<StatKind>().Select(k => (Formatting.StatShort(k), a.Cat.Record.Stats.Heritable[k], (Color?)Colour(a.Cat.Record.Stats.Heritable[k]))).Append(("Total", a.Keep.Total, null)).ToList();
        var grid = new Grid { ColumnDefinitions = [.. cells.Select(_ => new ColumnDefinition(GridLength.Star))] };
        for (var i = 0; i < cells.Count; i++)
        {
            var (text, value, colour) = cells[i];
            var (top, number) = (Look.Label(text, 10, Look.Muted), Look.Label(value.ToString(CultureInfo.InvariantCulture), 16, colour, bold: true));
            top.HorizontalTextAlignment = number.HorizontalTextAlignment = TextAlignment.Center;
            grid.Add(new VerticalStackLayout { top, number }, i);
        }

        return grid;
    }

    private static Color Colour(int stat) => stat switch { >= 6 => Look.Good, 5 => Look.Text, 4 => Look.Accent, _ => Look.Bad };

    private static void Tapped(View view, Action action)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => action();
        view.GestureRecognizers.Add(tap);
    }

    /// <summary>Any app or web page can open a link, so the user is asked before the phone takes a computer for its own.</summary>
    private async Task PairOfferedAsync()
    {
        if (_session.Cats is not null && App.TakeLink() is { } link)
        {
            await Pairing.OfferAsync(this, _session, link);
        }
    }

    private async Task GoAsync(Func<Page> page)
    {
        if (_navigating)
        {
            return; // a double tap
        }

        _navigating = true;
        try
        {
            await Navigation.PushAsync(page());
        }
        finally
        {
            _navigating = false;
        }
    }
}

/// <summary>What the user breeds for, the classes to have good cats for, and how many cats to keep.</summary>
internal sealed class GoalPage : ContentPage
{
    private const int Fewest = 4, Most = 30; // as in the desktop's settings

    public GoalPage(PhoneSession session)
    {
        Title = "My goal";
        BackgroundColor = Look.Back;
        var goals = TodaySheet.Goals;
        var about = Look.Label("", 13, Look.Muted);
        var goal = new Picker { Title = "What do you breed for?", ItemsSource = goals.Select(g => g.Name).ToList() };
        goal.SelectedIndexChanged += (_, _) =>
        {
            if (goal.SelectedIndex >= 0)
            {
                TodayChoice.Kind = goals[goal.SelectedIndex].Kind;
                about.Text = goals[goal.SelectedIndex].Text;
            }
        };
        goal.SelectedIndex = goals.ToList().FindIndex(g => g.Kind == TodayChoice.Kind);

        var keep = new Picker { Title = "How many cats to keep", ItemsSource = Enumerable.Range(Fewest, Most - Fewest + 1).Select(n => $"{n} cats").Prepend("Automatic: four to a room").ToList() };
        keep.SelectedIndex = TodayChoice.CatsToKeep is { } count ? Math.Clamp(count, Fewest, Most) - Fewest + 1 : 0;
        keep.SelectedIndexChanged += (_, _) => TodayChoice.CatsToKeep = keep.SelectedIndex > 0 ? keep.SelectedIndex + Fewest - 1 : null;

        var rows = new VerticalStackLayout
        {
            Padding = new Thickness(16, 8, 16, 32),
            Spacing = 4,
            Children =
            {
                CatDetailPage.Heading("What do you breed for?"), goal, about,
                CatDetailPage.Heading("How many cats to keep"), keep,
                CatDetailPage.Heading("Which classes do you want good cats for?"),
                Look.Label("Your best cat for each is never given away, and the class can be suggested for an expedition. Choose only classes you have unlocked. Your choices are remembered on this phone only.", 13, Look.Muted),
            },
        };
        Content = new ScrollView { Content = rows };
        if (session.Cats is not { Colony: { } colony } cats)
        {
            return;
        }

        var wanted = TodayChoice.Classes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var c in TeamSheet.Classes(colony.Catalog))
        {
            var box = new CheckBox { IsChecked = wanted.Contains(c.Id), Color = Look.Accent, VerticalOptions = LayoutOptions.Center };
            SemanticProperties.SetDescription(box, c.Name);
            box.CheckedChanged += (_, e) =>
            {
                _ = e.Value ? wanted.Add(c.Id) : wanted.Remove(c.Id);
                TodayChoice.Classes = [.. wanted];
            };
            rows.Add(ClassesPage.Row(cats, colony, c, box));
        }
    }
}
