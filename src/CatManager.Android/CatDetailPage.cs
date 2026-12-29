using System.Diagnostics;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.Skia;
using CatManager.Sync;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace CatManager.Phone;

/// <summary>One cat: large and alive at the top, what the save says about it below.</summary>
internal sealed class CatDetailPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly IReadOnlyList<CatOverview> _cats;
    private readonly SKGLView _view = new() { HasRenderLoop = false, EnableTouchEvents = true };
    private readonly Label _name = Look.Label("", 24, bold: true), _about = Look.Label("", 14, Look.Muted), _place = Look.Label("", 14, Look.Muted);
    private readonly VerticalStackLayout _sheet = new() { Spacing = 10, Padding = new Thickness(16, 8, 16, 32) };
    private readonly VerticalStackLayout _notes = new() { Spacing = 10 };
    private readonly ToolbarItem _star = new();
    private readonly ScrollView _scroll;
    private readonly Speaker _speaker = new();
    private readonly Stopwatch _clock = new();
    private volatile CatStage? _stage;
    private volatile SKPicture? _still;
    private Window? _window;
    private CatId _id;
    private CatRecord? _cat;
    private int _shown;
    private bool _visible;

    /// <param name="cats">The list the user came from; the arrows go through it in its order.</param>
    public CatDetailPage(PhoneSession session, IReadOnlyList<CatOverview> cats, CatId id)
    {
        _session = session;
        _cats = cats;
        _id = id;
        BackgroundColor = Look.Back;
        ToolbarItems.Add(_star);
        ToolbarItems.Add(new ToolbarItem("Notes", null, EditNotes));
        ToolbarItems.Add(new ToolbarItem("Family", null, ShowFamily));
        _star.Clicked += (_, _) =>
        {
            if (_cat is not null && _session.Cats?.Notes(_id) is { } notes)
            {
                _session.Save(_id.Value, notes, notes with { Favorite = !notes.Favorite });
            }
        };
        _view.PaintSurface += Paint;
        _view.Touch += (_, e) =>
        {
            if (e.ActionType == SKTouchAction.Pressed && _stage is { } stage)
            {
                Play(stage, stage.StartPetting());
            }
            else if (e.ActionType is SKTouchAction.Released or SKTouchAction.Cancelled or SKTouchAction.Exited)
            {
                _stage?.StopPetting();
            }

            e.Handled = true;
        };

        Button Arrow(string text, string says, int step)
        {
            var b = new Button { Text = text, WidthRequest = 56, HeightRequest = 48, VerticalOptions = LayoutOptions.Center };
            SemanticProperties.SetDescription(b, says);
            b.Clicked += (_, _) => Step(step);
            return b;
        }

        foreach (var l in new[] { _name, _about, _place })
        {
            l.HorizontalTextAlignment = TextAlignment.Center;
        }

        var head = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(12, 0) };
        head.Add(Arrow("◀", "Previous cat", -1));
        head.Add(new VerticalStackLayout { _name, _about, _place }, 1);
        head.Add(Arrow("▶", "Next cat", 1), 2);
        _scroll = new ScrollView { Content = _sheet };
        var grid = new Grid { RowDefinitions = [new(new GridLength(2, GridUnitType.Star)), new(GridLength.Auto), new(new GridLength(3, GridUnitType.Star))] };
        grid.Add(_view);
        grid.Add(head, 0, 1);
        grid.Add(_scroll, 0, 2);
        Content = grid;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;
        _window = Window;
        _window.Stopped += Pause;
        _window.Resumed += Resume;
        _session.CatsChanged += Refresh;
        _session.NotesChanged += ShowNotes;
        Show(_id);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _visible = false;
        _session.CatsChanged -= Refresh;
        _session.NotesChanged -= ShowNotes;
        if (_window is not null)
        {
            _window.Stopped -= Pause;
            _window.Resumed -= Resume;
        }

        Clear();
    }

    private void Pause(object? sender, EventArgs e)
    {
        _visible = false;
        _view.HasRenderLoop = false;
        _speaker.StopAll();
    }

    private void Resume(object? sender, EventArgs e)
    {
        _visible = true;
        _clock.Restart();
        _view.HasRenderLoop = _stage is not null;
        _view.InvalidateSurface();
    }

    private async void EditNotes()
    {
        if (_cat is { } cat && Navigation.NavigationStack is [.., var top] && top == this)
        {
            await Navigation.PushAsync(new NotesPage(_session, cat));
        }
    }

    /// <summary>The cat to show when this page is gone back to.</summary>
    public void Follow(CatId cat) => _id = cat;

    /// <summary>To the family tree: back to it when the user came from there, so that pages do not pile up.</summary>
    private async void ShowFamily()
    {
        if (_cat is null || Navigation.NavigationStack is not [.., var before, var top] || top != this)
        {
            return;
        }

        if (before is TreePage tree)
        {
            tree.Follow(_id);
            await Navigation.PopAsync();
        }
        else
        {
            await Navigation.PushAsync(new TreePage(_session, _cats, _id));
        }
    }

    /// <summary>The star and the notes at the top of the sheet.</summary>
    private void ShowNotes()
    {
        var notes = _cat is null ? CatNotes.Empty : _session.Cats?.Notes(_id) ?? CatNotes.Empty;
        _star.Text = notes.Favorite ? "★" : "☆";
        SemanticProperties.SetDescription(_star, notes.Favorite ? "Remove from favourites" : "Make a favourite");
        _notes.Clear();
        var text = new VerticalStackLayout { Spacing = 6 };
        if (notes.Tags.Count > 0)
        {
            text.Add(Look.Label(string.Join(" · ", notes.Tags), colour: Look.Accent));
        }

        if (notes.Note.Length > 0)
        {
            text.Add(Look.Label(notes.Note));
        }

        if (text.Count == 0)
        {
            text.Add(Look.Label("Tap to write a note or add tags.", colour: Look.Muted));
        }

        var card = Card(text);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => EditNotes();
        card.GestureRecognizers.Add(tap);
        _notes.Add(Heading("Your notes"));
        _notes.Add(card);
    }

    private void Refresh() => Show(_id);

    private void Clear()
    {
        _shown++;
        _view.HasRenderLoop = false;
        _speaker.StopAll();
        var old = _stage;
        _stage = null;
        _still = null;
        old?.Dispose();
    }

    private void Step(int step)
    {
        var at = -1;
        for (var i = 0; i < _cats.Count && at < 0; i++)
        {
            at = _cats[i].Id == _id ? i : -1;
        }

        if (_cats.Count > 0)
        {
            // From a relative that is not in the list, the arrows start at its first cat.
            Show(_cats[at < 0 ? 0 : (at + step + _cats.Count) % _cats.Count].Id);
        }
    }

    private async void Show(CatId id)
    {
        Clear();
        var turn = _shown;
        if (_session.Cats is not { Colony: { } colony } cats || !colony.Cats.TryGetValue(id, out var cat))
        {
            _cat = null;
            _name.Text = "This cat is not in the save any more";
            _about.Text = _place.Text = "";
            _sheet.Clear();
            return;
        }

        var other = _cat?.Id != id;
        _id = id;
        _cat = cat.Record;
        var sheet = CatSheet.Of(cat, colony, cats.ClassColours);
        var look = cats.LookOf(cat.Record);
        Title = sheet.Name;
        (_name.Text, _about.Text, _place.Text) = (sheet.Name, sheet.Subtitle, sheet.Status);
        Fill(sheet, cats, look);
        if (other)
        {
            _ = _scroll.ScrollToAsync(0, 0, false);
        }

        _view.InvalidateSurface();
        if (cats.Drawings is not { } drawings)
        {
            return;
        }

        try
        {
            if (cat.Whereabouts.Status == CatStatus.Dead)
            {
                var still = await Task.Run(() => drawings.Lying(look));
                if (turn == _shown)
                {
                    _still = still;
                    _view.InvalidateSurface();
                }

                return;
            }

            var idle = colony.Catalog.Classes.FirstOrDefault(k => k.Id == cat.Record.Collar)?.IdleAnimation;
            var stage = await Task.Run(() => CatStage.Create(drawings.Composer, drawings.Art, look, idle, cats.Effects, new Random()));
            if (turn != _shown)
            {
                stage?.Dispose(); // the user has gone on to another cat
                return;
            }

            _stage = stage;
            _clock.Restart();
            _view.HasRenderLoop = _visible && stage is not null;
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
        }
    }

    private void Fill(CatSheet sheet, PhoneCats cats, CatAppearance appearance)
    {
        _sheet.Clear();
        ShowNotes();
        _sheet.Add(_notes);
        var plan = new Button { Text = "Plan a kitten with this cat", BackgroundColor = Look.Card, TextColor = Look.Text };
        plan.Clicked += async (_, _) =>
        {
            if (Navigation.NavigationStack is [.., var top] && top == this)
            {
                _session.PlanWith(_id);
                await Navigation.PushAsync(new BreedingPage(_session));
            }
        };
        _sheet.Add(plan);
        Header("Stats");
        _sheet.Add(Card(Stats(sheet.Stats)));
        foreach (var section in sheet.Sections)
        {
            Header(section.Title);
            var facts = section.Title == "Facts";
            foreach (var line in section.Lines)
            {
                _sheet.Add(facts ? Fact(line) : Card(Trait(line, cats, appearance)));
            }
        }

        Header("Parents");
        if (sheet.ParentsNote is { } note)
        {
            _sheet.Add(Look.Label(note, colour: Look.Muted));
        }

        Relatives(sheet.Parents);
        if (sheet.Children.Count > 0)
        {
            Header($"Kittens ({sheet.Children.Count})");
            Relatives(sheet.Children);
        }
    }

    private void Header(string text) => _sheet.Add(Heading(text));

    internal static Label Heading(string text) => new() { Text = text, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Look.Accent, Margin = new Thickness(0, 8, 0, 0) };

    internal static Border Card(View content) => new() { BackgroundColor = Look.Card, StrokeThickness = 0, Padding = 12, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, Content = content };

    private static Grid Stats(IReadOnlyList<SheetStat> stats)
    {
        var grid = new Grid { ColumnDefinitions = [.. Enumerable.Range(0, 5).Select(_ => new ColumnDefinition(GridLength.Star))], RowSpacing = 4 };
        void Row(int row, string[] cells, Color?[] colours, bool bold)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var i = 0; i < cells.Length; i++)
            {
                var label = Look.Label(cells[i], 14, colours[i], bold || i == 4);
                label.HorizontalTextAlignment = i == 0 ? TextAlignment.Start : TextAlignment.End;
                grid.Add(label, i, row);
            }
        }

        Row(0, ["", "Born", "Levels", "Injury", "Now"], [.. Enumerable.Repeat(Look.Muted, 5)], false);
        for (var i = 0; i < stats.Count; i++)
        {
            var s = stats[i];
            Row(i + 1, [s.Name, $"{s.Born}", s.Levels == 0 ? "–" : Formatting.WithSign(s.Levels), s.Injuries == 0 ? "–" : Formatting.WithSign(s.Injuries), $"{s.Now}"],
                [null, null, Sign(s.Levels), Sign(s.Injuries), null], i == stats.Count - 1);
        }

        return grid;
    }

    private static Color Sign(int v) => v > 0 ? Look.Good : v < 0 ? Look.Bad : Look.Muted;

    internal static Grid Fact(SheetLine line)
    {
        var grid = new Grid { ColumnDefinitions = [new(new GridLength(2, GridUnitType.Star)), new(new GridLength(3, GridUnitType.Star))], ColumnSpacing = 10 };
        grid.Add(Look.Label(line.Title, colour: Look.Muted));
        grid.Add(Look.Label(line.Detail ?? ""), 1);
        return grid;
    }

    internal static Grid Trait(SheetLine line, PhoneCats cats, CatAppearance appearance)
    {
        var text = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
        text.Add(Look.Label(line.Title, 15, line.Bad ? Look.Bad : null, bold: true));
        if (line.Detail is { } detail)
        {
            text.Add(Look.Label(detail, 12, Look.Muted));
        }

        if (line.Description is { Length: > 0 } description)
        {
            text.Add(Look.Label(description, 13));
        }

        var grid = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 12 };
        if (line.Icon is { } icon && cats.Drawings is { } drawings)
        {
            var art = new ArtView { WidthRequest = 60, HeightRequest = 60, VerticalOptions = LayoutOptions.Start, Tile = drawings.HasFrames ? null : CatDrawings.Tile };
            art.Show(() => drawings.Icon(icon, appearance));
            grid.Add(art);
        }

        grid.Add(text, 1);
        return grid;
    }

    private void Relatives(IReadOnlyList<SheetCat> cats)
    {
        foreach (var c in cats)
        {
            if (!c.Known)
            {
                _sheet.Add(Look.Label(c.Label, colour: Look.Muted));
                continue;
            }

            var button = new Button { Text = c.Label, BackgroundColor = Look.Card, TextColor = Look.Text, HorizontalOptions = LayoutOptions.Fill };
            button.Clicked += (_, _) => Show(c.Id);
            _sheet.Add(button);
        }
    }

    private void Paint(object? sender, SKPaintGLSurfaceEventArgs e)
    {
        // This runs on the view's own drawing thread, where an exception would end the app.
        try
        {
            var canvas = e.Surface.Canvas;
            canvas.Clear(Look.BackSkia);
            var box = SKRect.Create(e.BackendRenderTarget.Width, e.BackendRenderTarget.Height);
            box.Inflate(-box.Width * 0.03f, -box.Height * 0.03f);
            if (_stage is { } stage)
            {
                var dt = _clock.Elapsed.TotalSeconds;
                _clock.Restart();
                Play(stage, stage.Advance(dt));
                stage.Draw(canvas, box);
            }
            else if (_still is { } still)
            {
                canvas.Concat(SkiaArt.Fit(still.CullRect, box));
                canvas.DrawPicture(still);
            }
        }
        catch (Exception ex)
        {
            _stage = null;
            Dispatcher.Dispatch(() => _session.Fail(ex));
        }
    }

    private void Play(CatStage stage, IReadOnlyList<CatSoundRequest> sounds)
    {
        if (_session.Cats?.Sounds is not { } voice || _cat is not { } cat)
        {
            return;
        }

        foreach (var s in sounds)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    var samples = voice.Samples(cat.Appearance, s, Speaker.Rate);
                    if (!ReferenceEquals(stage, _stage) || !_visible)
                    {
                        return; // the cat has left the screen
                    }

                    var seconds = samples.Select(_speaker.Play).DefaultIfEmpty().Max();
                    if (s.OpenMouth && seconds > 0)
                    {
                        stage.OpenMouth(seconds);
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or Java.Lang.Exception)
                {
                    global::Android.Util.Log.Warn("CatManager", ex.ToString());
                }
            });
        }
    }
}
