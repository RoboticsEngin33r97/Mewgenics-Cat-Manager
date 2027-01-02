using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>House Boss: what the save says is coming, how to prepare, and which retired cats to send.</summary>
internal sealed class BossPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly Picker _boss = new() { Title = "Boss", FontSize = 15 };
    private readonly VerticalStackLayout _coming = new() { Spacing = 10 }, _team = new() { Spacing = 10 };
    private HouseBossProfile? _chosen;
    private bool _filling, _navigating;
    private int _turn;

    public BossPage(PhoneSession session)
    {
        _session = session;
        Title = "House Boss";
        BackgroundColor = Look.Back;
        _boss.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling && _boss.SelectedIndex >= 0)
            {
                _chosen = BossSheet.Choices[_boss.SelectedIndex];
                Refresh();
            }
        };
        var choices = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                Look.Label("Who to send against", 12, Look.Muted),
                _boss,
                MemberCard.Switch("Weigh abilities and team roles", Weigh, on =>
                {
                    Preferences.Default.Set("HouseWeighAbilities", on);
                    Refresh();
                }),
            },
        };
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = new Thickness(12, 8, 12, 32), Spacing = 10, Children = { _coming, CatDetailPage.Card(choices), _team } },
        };
    }

    private static bool Weigh => Preferences.Default.Get("HouseWeighAbilities", true);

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

    private void Refresh() => _ = SuggestAsync();

    private async Task SuggestAsync()
    {
        var turn = ++_turn;
        try
        {
            if (_session.Cats is not { Colony: { } colony, Planner: { } planner } cats)
            {
                Say("There are no cats on the phone yet.");
                return;
            }

            var (chosen, weigh) = (_chosen, Weigh);
            var favourites = colony.Cats.Keys.Where(id => cats.Notes(id).Favorite).ToHashSet();
            var sheet = await Task.Run(() => BossSheet.Of(colony, planner.Kinship, favourites.Contains, chosen, weigh, TodayChoice.Goal(colony.Catalog), TodayChoice.CatsToKeep));
            if (turn == _turn)
            {
                Fill(sheet, cats);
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
        _coming.Clear();
        _team.Clear();
        _team.Add(Look.Label(text, colour: Look.Muted));
    }

    private void Fill(BossSheet sheet, PhoneCats cats)
    {
        var schedule = sheet.Schedule;
        _filling = true;
        _boss.ItemsSource = BossSheet.Choices.Select(b => b.Id == schedule.Boss?.Id ? b.Name + " (coming)" : b.Name).ToList();
        _boss.SelectedIndex = BossSheet.Choices.ToList().FindIndex(b => b.Id == sheet.Boss.Id);
        _filling = false;

        _coming.Clear();
        var colour = !schedule.Announced ? Look.Text : schedule.DaysLeft is <= 3 ? Look.Bad : Look.Accent;
        var card = new VerticalStackLayout { Spacing = 8, Children = { Look.Label(HouseBossGuide.Title(schedule), 19, colour, bold: true) } };
        Portraits(card, schedule.Boss, cats);
        card.Add(Look.Label(HouseBossGuide.Text(schedule), 13));
        if (sheet.Tips.Count > 0)
        {
            card.Add(Look.Label("How to prepare", 15, bold: true));
            foreach (var tip in sheet.Tips)
            {
                card.Add(MemberCard.Reason(tip.Kind, null, tip.Text));
            }
        }

        _coming.Add(CatDetailPage.Card(card));

        _team.Clear();
        if (!HouseBosses.IsAny(sheet.Boss))
        {
            var about = new VerticalStackLayout { Spacing = 8 };
            if (sheet.Boss.Id != schedule.Boss?.Id)
            {
                Portraits(about, sheet.Boss, cats);
                about.Add(Look.Label(HouseBossGuide.Description(sheet.Boss), 13));
            }

            about.Add(Look.Label("What helps and hurts", 15, bold: true));
            foreach (var counter in HouseBossGuide.Counters(sheet.Boss))
            {
                about.Add(MemberCard.Reason(counter.Kind, null, counter.Text));
            }

            about.Add(Look.Label("Source: " + sheet.Boss.Source, 12, Look.Muted));
            _team.Add(CatDetailPage.Card(about));
        }

        _team.Add(CatDetailPage.Heading("Send these"));
        _team.Add(Look.Label(sheet.Summary + (sheet.Team.Defenders.Count > 0 ? " The scores are estimates." : ""), 13, Look.Muted));
        List<CatOverview> all = [.. sheet.Team.Defenders.Concat(sheet.Team.Reserves).Select(d => d.Cat)];
        foreach (var d in sheet.Team.Defenders)
        {
            _team.Add(Card(d, all, cats));
        }

        if (sheet.Team.Reserves.Count > 0)
        {
            _team.Add(CatDetailPage.Heading("Reserves"));
            _team.Add(Look.Label("If one of them should stay home.", 13, Look.Muted));
            foreach (var d in sheet.Team.Reserves)
            {
                _team.Add(Card(d, all, cats));
            }
        }
    }

    private static void Portraits(VerticalStackLayout to, HouseBossProfile? boss, PhoneCats cats)
    {
        if (boss is null || cats.Drawings is not { HasPortraits: true } drawings || cats.Colony?.Cats.Values.FirstOrDefault() is not { } any)
        {
            return; // synced before the computer offered the portraits
        }

        var row = new HorizontalStackLayout { Spacing = 8 };
        foreach (var name in boss.Portraits)
        {
            var art = new ArtView { WidthRequest = 96, HeightRequest = 96 };
            SemanticProperties.SetDescription(art, boss.Name);
            art.Show(() => drawings.Icon(BossSheet.Portrait(name), any.Record.Appearance));
            row.Add(art);
        }

        to.Add(row);
    }

    private Border Card(HouseDefender d, IReadOnlyList<CatOverview> all, PhoneCats cats) =>
        MemberCard.Of(cats, d.Cat, d.Class?.Id, d.Class?.Name ?? "Collarless", $"#{d.Rank} of the retired cats, level {d.Cat.Record.Level}",
            d.Score.ToString("0.#", CultureInfo.InvariantCulture), d.Notes, d.Explain(), () => _ = OpenAsync(all, d.Cat));

    private async Task OpenAsync(IReadOnlyList<CatOverview> all, CatOverview cat)
    {
        if (_navigating)
        {
            return; // a double tap
        }

        _navigating = true;
        try
        {
            await Navigation.PushAsync(new CatDetailPage(_session, all, cat.Id));
        }
        finally
        {
            _navigating = false;
        }
    }
}
