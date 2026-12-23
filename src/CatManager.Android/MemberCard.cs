using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>A cat suggested for a team: face, class, points and why. Shared by the Team Builder and House Boss.</summary>
internal static class MemberCard
{
    /// <param name="classId">For the collar; null for a collarless cat.</param>
    /// <param name="calculation">How the points were counted, shown on request.</param>
    public static Border Of(PhoneCats cats, CatOverview cat, string? classId, string className, string rank, string score, IReadOnlyList<PairReason> notes, string calculation, Action tapped)
    {
        var face = new ArtView { WidthRequest = 72, HeightRequest = 72 };
        face.Show(cats.Face(cat));
        var name = Look.Label($"{Formatting.SexGlyph(cat.Record.Sex)} {cat.Name}", 17, bold: true);
        name.LineBreakMode = LineBreakMode.TailTruncation;
        var takes = new HorizontalStackLayout { Spacing = 6 };
        if (classId is not null && cats.Drawings is { HasFrames: true } drawings)
        {
            var collar = new ArtView { WidthRequest = 30, HeightRequest = 30 };
            collar.Show(() => drawings.Icon(TeamSheet.Collar(classId), cat.Record.Appearance));
            takes.Add(collar);
        }

        var cls = Look.Label(className, 16, Look.Accent, bold: true);
        cls.VerticalOptions = LayoutOptions.Center;
        takes.Add(cls);
        var head = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 12 };
        head.Add(face);
        head.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2, Children = { name, takes, Look.Label(rank, 12, Look.Muted) } }, 1);
        var points = Look.Label(score, 18, bold: true);
        points.VerticalOptions = LayoutOptions.Center;
        head.Add(points, 2);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => tapped();
        head.GestureRecognizers.Add(tap);

        var card = new VerticalStackLayout { Spacing = 8, Children = { head } };
        foreach (var note in notes)
        {
            card.Add(Reason(note.Kind, note.Brief, note.Text));
        }

        var sum = Look.Label(calculation, 12, Look.Muted);
        sum.IsVisible = false;
        var why = new Button { Text = "Show the calculation", FontSize = 12, Padding = new Thickness(10, 0), HeightRequest = 40, HorizontalOptions = LayoutOptions.Start, BackgroundColor = Look.Back, TextColor = Look.Text };
        why.Clicked += (_, _) =>
        {
            sum.IsVisible = !sum.IsVisible;
            why.Text = sum.IsVisible ? "Hide the calculation" : "Show the calculation";
        };
        card.Add(why);
        card.Add(sum);
        return CatDetailPage.Card(card);
    }

    /// <summary>A reason with + or − before it.</summary>
    public static Grid Reason(ReasonKind kind, string? brief, string text)
    {
        var (sign, colour) = kind switch { ReasonKind.Good => ("＋", Look.Good), ReasonKind.Bad => ("−", Look.Bad), _ => ("•", Look.Accent) };
        var says = new VerticalStackLayout { Spacing = 1 };
        if (brief is not null)
        {
            says.Add(Look.Label(brief, 14, bold: true));
        }

        says.Add(Look.Label(text, 13, brief is null ? null : Look.Muted));
        var row = new Grid { ColumnDefinitions = [new(new GridLength(18)), new(GridLength.Star)], ColumnSpacing = 6 };
        row.Add(Look.Label(sign, 15, colour, bold: true));
        row.Add(says, 1);
        return row;
    }

    /// <summary>A switch with its text.</summary>
    public static Grid Switch(string text, bool on, Action<bool> changed)
    {
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        var says = Look.Label(text);
        says.VerticalOptions = LayoutOptions.Center;
        var box = new Switch { IsToggled = on };
        SemanticProperties.SetDescription(box, text);
        box.Toggled += (_, e) => changed(e.Value);
        row.Add(says);
        row.Add(box, 1);
        return row;
    }
}
