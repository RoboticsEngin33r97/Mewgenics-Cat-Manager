using CatManager.Core.Models;
using CatManager.Sync;

namespace CatManager.Phone;

/// <summary>Writing about a cat. Saved by itself when the user leaves the page or the app, so nothing typed is lost.</summary>
internal sealed class NotesPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly CatRecord _cat;
    private readonly Microsoft.Maui.Controls.Switch _favourite = new() { VerticalOptions = LayoutOptions.Center };
    private readonly Entry _tags = new() { Placeholder = "tank, best breeder" };
    private readonly Editor _note = new() { Placeholder = "Write about this cat", AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 160 };
    private readonly FlexLayout _known = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
    private CatNotes _shown = CatNotes.Empty;
    private Window? _window;

    public NotesPage(PhoneSession session, CatRecord cat)
    {
        _session = session;
        _cat = cat;
        Title = cat.Name;
        BackgroundColor = Look.Back;
        var favourite = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        favourite.Add(new Label { Text = "★ Favourite", FontSize = 16, TextColor = Look.Text, VerticalOptions = LayoutOptions.Center });
        favourite.Add(_favourite, 1);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16,
                Spacing = 10,
                Children =
                {
                    favourite, Look.Label("Tags, with commas between", 14, Look.Muted), _tags, _known, Look.Label("Note", 14, Look.Muted), _note,
                    Look.Label("Saved when you go back. The computer gets it when it is reachable.", 12, Look.Muted),
                },
            },
        };
        Show(session.Cats?.Notes(cat.Id) ?? CatNotes.Empty);
        ListKnownTags();
        _tags.TextChanged += (_, _) => ListKnownTags();
    }

    private CatNotes Typed => new(_note.Text ?? "", CatNotes.ParseTags(_tags.Text), _favourite.IsToggled);

    private void Show(CatNotes notes)
    {
        _favourite.IsToggled = notes.Favorite;
        _tags.Text = string.Join(", ", notes.Tags);
        _note.Text = notes.Note;

        // What the fields made of it (line ends, spaces) is what later typing is compared with.
        _shown = Typed;
    }

    /// <summary>The tags used on other cats, to add with a tap.</summary>
    private void ListKnownTags()
    {
        _known.Clear();
        var used = CatNotes.ParseTags(_tags.Text);
        var tags = _session.Cats?.Library is { OpenSave: { } key } library ? library.Tags(key) : [];
        foreach (var tag in tags.Except(used, StringComparer.OrdinalIgnoreCase).Take(12))
        {
            var add = new Button { Text = "+ " + tag, FontSize = 13, BackgroundColor = Look.Card, TextColor = Look.Text, Margin = new Thickness(0, 0, 8, 8) };
            add.Clicked += (_, _) => _tags.Text = string.Join(", ", CatNotes.ParseTags(_tags.Text).Append(tag));
            _known.Add(add);
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _window = Window;
        _window.Stopped += SaveNow;
        _session.NotesChanged += Refresh;
        _session.CatsChanged += Refresh;
    }

    protected override void OnDisappearing()
    {
        _session.NotesChanged -= Refresh;
        _session.CatsChanged -= Refresh;
        if (_window is not null)
        {
            _window.Stopped -= SaveNow;
        }

        Save();
        base.OnDisappearing();
    }

    private void SaveNow(object? sender, EventArgs e) => Save();

    private void Save()
    {
        var typed = Typed;
        if (typed.SameAs(_shown))
        {
            return;
        }

        var before = _shown;
        try
        {
            _shown = typed; // saving tells this page too, which must not take it for someone else's change
            var now = _session.Save(_cat.Id.Value, before, typed);
            if (!now.SameAs(typed))
            {
                Show(now);
            }
        }
        catch (Exception ex)
        {
            _shown = before; // still unsaved: try again next time
            _session.Fail(ex);
        }
    }

    /// <summary>A sync brought news: show it, unless the user is typing. Then both are joined when it is saved.</summary>
    private void Refresh()
    {
        var now = _session.Cats?.Notes(_cat.Id) ?? CatNotes.Empty;
        if (Typed.SameAs(_shown) && !now.SameAs(_shown))
        {
            Show(now);
        }
    }
}
