using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>What the user asks of the Team Builder; remembered on this phone.</summary>
internal static class TeamChoice
{
    public static TeamWishes Wishes
    {
        get => new(
            Preferences.Default.Get<string?>("TeamClasses", null) is { } ids ? ids.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase) : null,
            Math.Clamp(Preferences.Default.Get("TeamSize", TeamPlanner.MaxTeamSize), 1, TeamPlanner.MaxTeamSize),
            Preferences.Default.Get("TeamKeepBestPairs", true),
            Preferences.Default.Get("TeamWeighAbilities", true),
            Preferences.Default.Get("TeamDifficulty", 0));
        set
        {
            if (value.Classes is { } classes)
            {
                Preferences.Default.Set("TeamClasses", string.Join(',', classes));
            }

            Preferences.Default.Set("TeamSize", value.Size);
            Preferences.Default.Set("TeamKeepBestPairs", value.LeaveBreeders);
            Preferences.Default.Set("TeamWeighAbilities", value.WeighAbilities);
            Preferences.Default.Set("TeamDifficulty", value.Difficulty);
        }
    }
}

/// <summary>Team Builder: who to send on the next adventure, and the class each cat should take.</summary>
internal sealed class TeamPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly Button _classes = new() { FontSize = 13, BackgroundColor = Look.Back, TextColor = Look.Text };
    private readonly Picker _difficulty = new() { Title = "Difficulty", FontSize = 14, IsVisible = false };
    private readonly Label _summary = Look.Label("", 13, Look.Muted);
    private readonly Grid _tabs = new() { ColumnSpacing = 8 };
    private readonly VerticalStackLayout _team = new() { Spacing = 10 };
    private TeamSheet? _sheet;
    private int _shown, _turn;
    private bool _navigating;

    public TeamPage(PhoneSession session)
    {
        _session = session;
        Title = "Team Builder";
        BackgroundColor = Look.Back;
        var wishes = TeamChoice.Wishes;
        var size = new Picker { Title = "Cats in the team", FontSize = 14, ItemsSource = Enumerable.Range(1, TeamPlanner.MaxTeamSize).Select(n => n == 1 ? "1 cat" : $"{n} cats").ToList(), SelectedIndex = wishes.Size - 1 };
        size.SelectedIndexChanged += (_, _) =>
        {
            if (size.SelectedIndex >= 0)
            {
                Wish(w => w with { Size = size.SelectedIndex + 1 });
            }
        };
        _classes.Clicked += (_, _) => _ = GoAsync(() => new ClassesPage(_session));
        _difficulty.SelectedIndexChanged += (_, _) =>
        {
            if (_difficulty.SelectedIndex >= 0 && _difficulty.SelectedIndex != TeamChoice.Wishes.Difficulty)
            {
                Wish(w => w with { Difficulty = _difficulty.SelectedIndex });
            }
        };
        var top = new Grid { ColumnDefinitions = [new(GridLength.Star), new(new GridLength(2, GridUnitType.Star))], ColumnSpacing = 10 };
        top.Add(size);
        top.Add(_classes, 1);
        var choices = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                top,
                _difficulty,
                MemberCard.Switch("Weigh the cats' abilities", wishes.WeighAbilities, on => Wish(w => w with { WeighAbilities = on })),
                MemberCard.Switch("Leave the best breeding pairs home", wishes.LeaveBreeders, on => Wish(w => w with { LeaveBreeders = on })),
            },
        };
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = new Thickness(12, 8, 12, 32), Spacing = 10, Children = { CatDetailPage.Card(choices), _summary, _tabs, _team } },
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _session.CatsChanged += Refresh;
        _session.NotesChanged += Refresh; // favourites count as breeders to keep
        Refresh();
    }

    protected override void OnDisappearing()
    {
        _session.CatsChanged -= Refresh;
        _session.NotesChanged -= Refresh;
        base.OnDisappearing();
    }

    private void Wish(Func<TeamWishes, TeamWishes> change)
    {
        TeamChoice.Wishes = change(TeamChoice.Wishes);
        Refresh();
    }

    private void Refresh() => _ = SuggestAsync();

    private async Task SuggestAsync()
    {
        var turn = ++_turn;
        try
        {
            if (_session.Cats is not { Colony: { } colony, Planner: { } planner } cats)
            {
                _sheet = null;
                _classes.Text = "Classes";
                Fill("There are no cats on the phone yet.");
                return;
            }

            var wishes = TeamChoice.Wishes;
            _classes.Text = $"Classes: {TeamSheet.Ticked(colony.Catalog, wishes).Count} of {TeamSheet.Classes(colony.Catalog).Count} unlocked";
            var levels = colony.Catalog.Difficulties;
            if (!_difficulty.IsVisible && levels.Count > 0)
            {
                _difficulty.ItemsSource = levels.Select(d => "Difficulty: " + d.Name).ToList();
                _difficulty.SelectedIndex = Math.Clamp(wishes.Difficulty, 0, levels.Count - 1);
                _difficulty.IsVisible = true;
            }

            var favourites = colony.Cats.Keys.Where(id => cats.Notes(id).Favorite).ToHashSet();
            var sheet = await Task.Run(() => TeamSheet.Of(colony, planner.Kinship, favourites.Contains, wishes, TodayChoice.Goal(colony.Catalog), TodayChoice.CatsToKeep));
            if (turn == _turn)
            {
                _sheet = sheet;
                _shown = 0;
                Fill(sheet.Summary);
            }
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
            _sheet = null;
            Fill("Something went wrong: " + ex.Message);
        }
    }

    private void Fill(string summary)
    {
        _summary.Text = summary;
        _tabs.Clear();
        _tabs.ColumnDefinitions.Clear();
        _team.Clear();
        if (_sheet is not { Teams.Count: > 0 } sheet || _session.Cats is not { } cats)
        {
            return;
        }

        for (var i = 0; i < sheet.Teams.Count; i++)
        {
            var at = i;
            var tab = new Button
            {
                Text = i == 0 ? "Suggested" : $"Alternative {i}", FontSize = 13, Padding = new Thickness(4, 0), BackgroundColor = Look.Card,
                TextColor = i == _shown ? Look.Accent : Look.Text, FontAttributes = i == _shown ? FontAttributes.Bold : FontAttributes.None,
            };
            tab.Clicked += (_, _) =>
            {
                _shown = at;
                Fill(_summary.Text);
            };
            _tabs.ColumnDefinitions.Add(new(GridLength.Star));
            _tabs.Add(tab, i);
        }

        var (team, answers, warnings) = sheet.Teams[_shown];
        _team.Add(Look.Label(AdventureGuide.Explain(team), 13, Look.Muted));
        foreach (var w in warnings)
        {
            _team.Add(MemberCard.Reason(w.Kind, w.Brief, w.Text));
        }

        foreach (var member in team.Members)
        {
            _team.Add(Member(member, [.. team.Members.Select(m => m.Cat)], cats));
        }

        if (answers.Count > 0)
        {
            _team.Add(Look.Label("What helps in most fights", 16, bold: true));
            foreach (var a in answers)
            {
                _team.Add(MemberCard.Reason(a.Kind, null, a.Text));
            }
        }
    }

    private Border Member(TeamMember member, IReadOnlyList<CatOverview> team, PhoneCats cats) =>
        MemberCard.Of(cats, member.Cat, member.Class.Id, member.Class.Name, $"#{member.Rank} of {member.Candidates} for {member.Class.Name}", Number(member.Total), member.Notes,
            member.Explain(), () => _ = GoAsync(() => new CatDetailPage(_session, team, member.Cat.Id)));

    private static string Number(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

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

/// <summary>Which collars the player can choose; the save is not read for this.</summary>
internal sealed class ClassesPage : ContentPage
{
    /// <summary>A class with its collar, name and check box; a tap on the name ticks it too.</summary>
    internal static Grid Row(PhoneCats cats, ColonyModel colony, Core.GameData.ClassInfo c, CheckBox box)
    {
        var row = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(new GridLength(36)), new(GridLength.Star)], ColumnSpacing = 8, MinimumHeightRequest = 46 };
        row.Add(box);
        if (cats.Drawings is { HasFrames: true } drawings && colony.Cats.Values.FirstOrDefault() is { } any)
        {
            var collar = new ArtView { WidthRequest = 36, HeightRequest = 36, VerticalOptions = LayoutOptions.Center };
            collar.Show(() => drawings.Icon(TeamSheet.Collar(c.Id), any.Record.Appearance));
            row.Add(collar, 1);
        }

        var name = Look.Label(c.Name, 16);
        name.VerticalOptions = LayoutOptions.Center;
        row.Add(name, 2);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => box.IsChecked = !box.IsChecked;
        name.GestureRecognizers.Add(tap);
        return row;
    }

    public ClassesPage(PhoneSession session)
    {
        Title = "Unlocked classes";
        BackgroundColor = Look.Back;
        var rows = new VerticalStackLayout { Padding = new Thickness(16, 8, 16, 32), Spacing = 4 };
        rows.Add(Look.Label("Tick the collars you can choose in the game. This is not read from the save, and it is remembered on this phone only.", 13, Look.Muted));
        Content = new ScrollView { Content = rows };
        if (session.Cats?.Colony is not { } colony)
        {
            return;
        }

        var classes = TeamSheet.Classes(colony.Catalog);
        var ticked = TeamSheet.Ticked(colony.Catalog, TeamChoice.Wishes).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var boxes = new List<(CheckBox Box, bool Advanced)>();
        void Save() => TeamChoice.Wishes = TeamChoice.Wishes with { Classes = ticked };

        Button All(string text, bool advanced)
        {
            var b = new Button { Text = text, FontSize = 13, BackgroundColor = Look.Card, TextColor = Look.Text };
            b.Clicked += (_, _) => boxes.ForEach(x => x.Box.IsChecked = advanced || !x.Advanced);
            return b;
        }

        rows.Add(new HorizontalStackLayout { Spacing = 8, Children = { All("Basic classes", false), All("All classes", true) } });
        foreach (var group in classes.GroupBy(c => c.Advanced))
        {
            rows.Add(CatDetailPage.Heading(group.Key ? "Advanced" : "Basic"));
            foreach (var c in group)
            {
                var box = new CheckBox { IsChecked = ticked.Contains(c.Id), Color = Look.Accent, VerticalOptions = LayoutOptions.Center };
                SemanticProperties.SetDescription(box, c.Name);
                box.CheckedChanged += (_, e) =>
                {
                    _ = e.Value ? ticked.Add(c.Id) : ticked.Remove(c.Id);
                    Save();
                };
                boxes.Add((box, c.Advanced));
                var row = Row(session.Cats, colony, c, box);
                rows.Add(row);
            }
        }
    }
}
