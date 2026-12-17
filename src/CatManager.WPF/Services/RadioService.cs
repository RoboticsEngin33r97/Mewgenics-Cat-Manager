using System.IO;
using CatManager.GameData;
using CatManager.GameData.Audio;
using Microsoft.Extensions.Logging;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace CatManager.WPF.Services;

/// <summary>
/// Plays the game's radio songs from the user's Mewgenics installation. A song's compressed bytes are read into memory
/// and decoded while it plays; nothing is written to disk and the app offers no way to save or export the music.
/// Create and use it on the UI thread: <see cref="Ended"/> is raised there.
/// </summary>
public sealed partial class RadioService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly ILogger<RadioService> _logger;
    private Task<RadioLibrary?>? _loading;
    private string? _loadedPath;
    private WaveOutEvent? _output;
    private VolumeSampleProvider? _volume;
    private SongProvider? _song;
    private bool _closing;

    public RadioService(SettingsService settings, ILogger<RadioService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Raised on the UI thread when a song has played to its end.</summary>
    public event EventHandler? Ended;

    public string? UnavailableReason { get; private set; }

    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;

    /// <summary>Played part and length of the current song; zero when nothing is loaded.</summary>
    public (TimeSpan Position, TimeSpan Duration) Progress => _song is { } s ? (s.Position, s.Duration) : (TimeSpan.Zero, TimeSpan.Zero);

    public float Volume
    {
        get => _volume?.Volume ?? 0;
        set
        {
            if (_volume is not null)
            {
                _volume.Volume = Math.Clamp(value, 0, 1);
            }
        }
    }

    public Task<RadioLibrary?> LibraryAsync()
    {
        var path = GameCatalogService.ResolvePackagePath(_settings.Current);
        if (_loading is null || _loadedPath != path)
        {
            _loadedPath = path;
            _loading = Task.Run(() => Load(path));
        }

        return _loading;
    }

    /// <summary>Starts a song from the beginning at the given volume. False when it cannot be played.</summary>
    public async Task<bool> PlayAsync(RadioSong song, float volume)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (await LibraryAsync() is not { } library)
        {
            return false;
        }

        Close();
        try
        {
            var playback = await Task.Run(() => library.Open(song));
            _song = new SongProvider(playback);
            _volume = new VolumeSampleProvider(_song) { Volume = Math.Clamp(volume, 0, 1) };
            _output = new WaveOutEvent { DesiredLatency = 200 };
            _output.PlaybackStopped += OnStopped;
            _output.Init(_volume);
            _output.Play();
            UnavailableReason = null;
            return true;
        }
        catch (Exception ex) when (ex is NAudio.MmException or InvalidOperationException or InvalidDataException or IOException or ArgumentException)
        {
            UnavailableReason = "Could not play " + song.Title + ": " + ex.Message;
            LogPlayFailed(ex, song.Id);
            Close();
            return false;
        }
    }

    public void Pause() => _output?.Pause();

    public void Resume() => _output?.Play();

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (_closing || !ReferenceEquals(sender, _output))
        {
            return;
        }

        if (e.Exception is not null)
        {
            LogPlayFailed(e.Exception, "output");
        }

        Ended?.Invoke(this, EventArgs.Empty);
    }

    private void Close()
    {
        _closing = true;
        try
        {
            _output?.Stop();
            _output?.Dispose();
        }
        finally
        {
            _output = null;
            _song?.Dispose();
            _song = null;
            _volume = null;
            _closing = false;
        }
    }

    private RadioLibrary? Load(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            UnavailableReason = "Mewgenics installation (resources.gpak) not found.";
            return null;
        }

        try
        {
            var library = RadioLibrary.Load(GpakArchive.Open(path));
            UnavailableReason = library is null ? "This game version has no radio." : null;
            return library;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
        {
            UnavailableReason = "Could not read the radio: " + ex.Message;
            LogLoadFailed(ex, path);
            return null;
        }
    }

    public void Dispose() => Close();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Radio: could not play {Song}")]
    private partial void LogPlayFailed(Exception ex, string song);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Radio: could not read {Path}")]
    private partial void LogLoadFailed(Exception ex, string path);

    /// <summary>Feeds the decoded song to the output; counts what was played for the progress display.</summary>
    private sealed class SongProvider(RadioPlayback playback) : ISampleProvider, IDisposable
    {
        private readonly Lock _lock = new();
        private long _samples;
        private bool _disposed;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(playback.SampleRate, playback.Channels);

        public TimeSpan Duration { get; } = playback.Duration;

        public TimeSpan Position => TimeSpan.FromSeconds((double)Interlocked.Read(ref _samples) / (WaveFormat.SampleRate * WaveFormat.Channels));

        public int Read(float[] buffer, int offset, int count)
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return 0;
                }

                var n = playback.Read(buffer, offset, count);
                Interlocked.Add(ref _samples, n);
                return n;
            }
        }

        // The output thread may still be reading when a new song starts: wait for it, then free the decoder.
        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                playback.Dispose();
            }
        }
    }
}
