namespace CatManager.Phone;

/// <summary>The computer, and the game's files on the phone.</summary>
internal sealed class SettingsPage : ContentPage
{
    private readonly PhoneSession _session;
    private readonly Label _computer = Look.Label(""), _status = Look.Label("", 13, Look.Muted);
    private readonly Button _pair = new() { Text = "Pair with computer" };
    private readonly Microsoft.Maui.Controls.Switch _keep = new();
    private bool _setting;

    public SettingsPage(PhoneSession session)
    {
        _session = session;
        Title = "Settings";
        BackgroundColor = Look.Back;
        _pair.Clicked += async (_, _) => await Pairing.PasteAsync(this, session);
        _keep.Toggled += async (_, e) => await KeepAsync(e.Value);
        var keep = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 12 };
        keep.Add(Look.Label("Keep the game's art and sounds on this phone, encrypted, so that cats move and sound away from home. Switching this off deletes them."));
        keep.Add(_keep, 1);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16,
                Spacing = 14,
                Children = { Look.Label("Computer", 18, bold: true), _computer, _pair, _status, Look.Label("Game files", 18, bold: true), keep,
                    Look.Label("Pages", 18, bold: true), MemberCard.Switch("Show advanced pages: breeding, best pairs, statistics, Team Builder and House Boss", TodayChoice.ShowAdvanced, on => TodayChoice.ShowAdvanced = on),
                     Look.Label($"Version {AppInfo.VersionString}", 13, Look.Muted) },
            },
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _session.Changed += Describe;
        Describe();
    }

    protected override void OnDisappearing()
    {
        _session.Changed -= Describe;
        base.OnDisappearing();
    }

    private void Describe()
    {
        _computer.Text = _session.Cats?.Library.Computer is { } pc ? $"Paired with {pc.Name}" : "Not paired";
        _status.Text = _session.Status;
        _pair.IsEnabled = !_session.Busy;
        _keep.IsEnabled = !_session.Busy && _session.IsPaired;
        _setting = true;
        _keep.IsToggled = _session.Cats?.Library.KeepGameData == true;
        _setting = false;
    }

    private async Task KeepAsync(bool keep)
    {
        if (_setting)
        {
            return;
        }

        if (!keep && !await DisplayAlertAsync("Delete the game's files?", "Cats are then shown without pictures and sounds until you fetch the files again at home.", "Delete", "Keep"))
        {
            Describe();
            return;
        }

        await _session.KeepGameDataAsync(keep);
    }
}
