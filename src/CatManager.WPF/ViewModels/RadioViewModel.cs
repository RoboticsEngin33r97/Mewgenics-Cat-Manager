using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CatManager.GameData.Audio;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>A song in the radio's list.</summary>
public sealed record RadioSongItem(RadioSong Song)
{
    public string Title => Song.Locked ? Song.Title + "  (unlocked later in the game)" : Song.Title;
}

/// <summary>
/// The radio bar: the game's radio songs, picked by hand or at random, with repeat, shuffle, volume, play and pause.
/// Nothing plays until the user presses play.
/// </summary>
public sealed partial class RadioViewModel : ObservableObject
{
    private readonly RadioService _radio;
    private readonly SettingsService _settings;
    private readonly Random _rng = new();
    private readonly DispatcherTimer _timer;
    private IReadOnlyList<RadioSong> _all = [];
    private bool _suspend;

    public RadioViewModel(RadioService radio, SettingsService settings)
    {
        _radio = radio;
        _settings = settings;
        var s = settings.Current;
        _suspend = true;
        Volume = Math.Round(s.RadioVolume * 100);
        Repeat = s.RadioRepeat;
        Shuffle = s.RadioShuffle;
        IncludeLocked = s.RadioIncludeLocked;
        IsVisible = s.ShowRadio;
        _suspend = false;
        _radio.Ended += (_, _) => _ = OnEndedAsync();
        _settings.Changed += (_, _) => IsVisible = _settings.Current.ShowRadio;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => UpdateProgress();
        _ = LoadAsync();
    }

    public ObservableCollection<RadioSongItem> Songs { get; } = [];

    [ObservableProperty] public partial RadioSongItem? SelectedSong { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; private set; }
    [ObservableProperty] public partial bool IsAvailable { get; private set; }
    [ObservableProperty] public partial bool IsVisible { get; private set; }
    [ObservableProperty] public partial bool Repeat { get; set; }
    [ObservableProperty] public partial bool Shuffle { get; set; }
    [ObservableProperty] public partial bool IncludeLocked { get; set; }

    /// <summary>Volume in percent (0–100).</summary>
    [ObservableProperty] public partial double Volume { get; set; }

    [ObservableProperty] public partial string ProgressText { get; private set; } = "";
    [ObservableProperty] public partial double ProgressFraction { get; private set; }
    [ObservableProperty] public partial string Status { get; private set; } = "Loading the radio…";

    private async Task LoadAsync()
    {
        var library = await _radio.LibraryAsync();
        _all = library?.Songs ?? [];
        IsAvailable = _all.Count > 0;
        Status = IsAvailable ? "" : _radio.UnavailableReason ?? "No radio songs found.";
        Refill();
    }

    private void Refill()
    {
        var current = SelectedSong?.Song;
        _suspend = true;
        Songs.Clear();
        foreach (var s in _all.Where(s => IncludeLocked || !s.Locked))
        {
            Songs.Add(new RadioSongItem(s));
        }

        SelectedSong = Songs.FirstOrDefault(i => i.Song == current) ?? Songs.FirstOrDefault();
        _suspend = false;
    }

    partial void OnSelectedSongChanged(RadioSongItem? value)
    {
        // Picking a song from the list plays it, unless the radio is paused or stopped: then it waits for play.
        if (!_suspend && value is not null && IsPlaying)
        {
            _ = StartAsync(value);
        }
    }

    [RelayCommand]
    private async Task PlayPause()
    {
        if (IsPlaying)
        {
            _radio.Pause();
            IsPlaying = false;
            _timer.Stop();
            return;
        }

        if (_radio.Progress.Duration > TimeSpan.Zero && _radio.Progress.Position < _radio.Progress.Duration)
        {
            _radio.Resume();
            IsPlaying = true;
            _timer.Start();
            return;
        }

        if (SelectedSong is { } song)
        {
            await StartAsync(song);
        }
    }

    /// <summary>Plays a random song other than the current one.</summary>
    [RelayCommand]
    private Task RandomSong()
    {
        if (Songs.Count == 0)
        {
            return Task.CompletedTask;
        }

        var others = Songs.Where(s => s != SelectedSong).ToList();
        var pick = others.Count > 0 ? others[_rng.Next(others.Count)] : Songs[0];
        _suspend = true;
        SelectedSong = pick;
        _suspend = false;
        return StartAsync(pick);
    }

    [RelayCommand]
    private Task Next() => Step(+1);

    [RelayCommand]
    private Task Previous() => Step(-1);

    private Task Step(int direction)
    {
        if (Songs.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (Shuffle && direction > 0)
        {
            return RandomSong();
        }

        var i = SelectedSong is { } s ? Songs.IndexOf(s) : -1;
        var pick = Songs[((i + direction) % Songs.Count + Songs.Count) % Songs.Count];
        _suspend = true;
        SelectedSong = pick;
        _suspend = false;
        return StartAsync(pick);
    }

    private async Task StartAsync(RadioSongItem item)
    {
        var ok = await _radio.PlayAsync(item.Song, (float)(Volume / 100));
        IsPlaying = ok;
        Status = ok ? "" : _radio.UnavailableReason ?? "";
        if (ok)
        {
            _timer.Start();
        }

        UpdateProgress();
    }

    private async Task OnEndedAsync()
    {
        IsPlaying = false;
        _timer.Stop();
        if (Repeat && SelectedSong is { } song)
        {
            await StartAsync(song);
        }
        else
        {
            await Step(+1);
        }
    }

    private void UpdateProgress()
    {
        var (pos, len) = _radio.Progress;
        ProgressFraction = len > TimeSpan.Zero ? Math.Clamp(pos / len, 0, 1) : 0;
        ProgressText = len > TimeSpan.Zero ? $"{Time(pos)} / {Time(len)}" : "";
    }

    private static string Time(TimeSpan t) => t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);

    partial void OnVolumeChanged(double value)
    {
        _radio.Volume = (float)(value / 100);
        if (!_suspend)
        {
            _settings.Update(s => s with { RadioVolume = Math.Clamp(Math.Round(value) / 100, 0, 1) });
        }
    }

    partial void OnRepeatChanged(bool value)
    {
        if (!_suspend)
        {
            _settings.Update(s => s with { RadioRepeat = value });
        }
    }

    partial void OnShuffleChanged(bool value)
    {
        if (!_suspend)
        {
            _settings.Update(s => s with { RadioShuffle = value });
        }
    }

    partial void OnIncludeLockedChanged(bool value)
    {
        if (!_suspend)
        {
            _settings.Update(s => s with { RadioIncludeLocked = value });
            Refill();
        }
    }

    partial void OnIsVisibleChanged(bool value)
    {
        if (!value && IsPlaying)
        {
            _radio.Pause();
            IsPlaying = false;
            _timer.Stop();
        }
    }
}
