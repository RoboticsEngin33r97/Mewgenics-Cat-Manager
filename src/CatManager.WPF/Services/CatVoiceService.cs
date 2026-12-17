using CatManager.Core.Models;
using CatManager.GameData;
using CatManager.GameData.Audio;
using Microsoft.Extensions.Logging;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace CatManager.WPF.Services;

/// <summary>
/// Plays the cats' own voices from the user's Mewgenics installation (audio/voices in resources.gpak; nothing is
/// bundled). A cat's save record names its voice set and pitch; one file of the asked group is picked at random, as the
/// game's sound groups do, and played at the cat's pitch (as a playback-rate factor: ESTIMATED).
/// </summary>
public sealed partial class CatVoiceService : IDisposable
{
    private const int OutputRate = 44100;

    private readonly SettingsService _settings;
    private readonly ILogger<CatVoiceService> _logger;
    private readonly Random _rng = new();
    private readonly Lock _lock = new();
    private Task<CatVoiceLibrary?>? _loading;
    private string? _loadedPath;
    private WaveOutEvent? _output;
    private MixingSampleProvider? _mixer;
    private VolumeSampleProvider? _volume;
    private bool _outputFailed;

    public CatVoiceService(SettingsService settings, ILogger<CatVoiceService> logger)
    {
        _settings = settings;
        _logger = logger;
        _settings.Changed += (_, _) =>
        {
            if (_volume is not null)
            {
                _volume.Volume = (float)Math.Clamp(_settings.Current.CatSoundVolume, 0, 1);
            }

            if (!_settings.Current.CatSounds)
            {
                StopAll();
            }
        };
    }

    /// <summary>Why no sound plays, once loading or the audio device has failed.</summary>
    public string? UnavailableReason { get; private set; }

    public bool Enabled => _settings.Current.CatSounds;

    /// <summary>
    /// Starts a sound of the cat's voice group (Normal, Happy, Purr, ...). Returns its length in seconds, or null when
    /// nothing plays (sound off, no such voice, or no audio device).
    /// </summary>
    public async Task<double?> PlayAsync(CatAppearance appearance, string group)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        if (!Enabled || string.IsNullOrEmpty(appearance.Voice))
        {
            return null;
        }

        var library = await LibraryAsync().ConfigureAwait(false);
        if (library?.Voice(appearance.Voice) is not { } voice || voice.Group(group) is not { Files.Count: > 0 } g)
        {
            return null;
        }

        string file;
        double groupPitch;
        float groupVolume;
        lock (_lock)
        {
            file = g.Files[_rng.Next(g.Files.Count)];
            groupPitch = Between(g.Pitch);
            groupVolume = (float)Between(g.Volume);
        }

        var samples = await Task.Run(() =>
        {
            var clip = library.Clip(voice, file);
            var pitch = (appearance.VoicePitch is > 0 and < 10 ? appearance.VoicePitch : 1) * groupPitch;
            return clip is null ? null : Resampler.ToMono(clip, pitch, OutputRate, groupVolume);
        }).ConfigureAwait(false);
        if (samples is null || samples.Length == 0 || !Enabled)
        {
            return null;
        }

        lock (_lock)
        {
            if (EnsureOutput() is not { } mixer)
            {
                return null;
            }

            mixer.AddMixerInput(new ClipProvider(samples, mixer.WaveFormat));
        }

        return (double)samples.Length / OutputRate;
    }

    /// <summary>The game's effect sounds (with the sounds tied to cat animations); null when unavailable.</summary>
    public async Task<GameSoundBank?> EffectsAsync()
    {
        var library = await LibraryAsync().ConfigureAwait(false);
        return library is null ? null : await Task.Run(() => library.Effects).ConfigureAwait(false);
    }

    /// <summary>
    /// Plays an effect group of the game's sound file (and the groups it triggers): one random file each, at the group's
    /// own pitch and volume range. Off when cat sounds or sound effects are switched off.
    /// </summary>
    public async Task PlayEffectAsync(string group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (!Enabled || !_settings.Current.CatEffectSounds)
        {
            return;
        }

        var library = await LibraryAsync().ConfigureAwait(false);
        if (library?.Effects is not { } bank)
        {
            return;
        }

        foreach (var g in bank.Resolve(group))
        {
            string file;
            double pitch;
            float volume;
            lock (_lock)
            {
                file = g.Files[_rng.Next(g.Files.Count)];
                pitch = Between(g.Pitch);
                volume = (float)Between(g.Volume);
            }

            var samples = await Task.Run(() => library.Clip(bank.Folder, file) is { } clip ? Resampler.ToMono(clip, pitch, OutputRate, volume) : null).ConfigureAwait(false);
            if (samples is { Length: > 0 })
            {
                lock (_lock)
                {
                    EnsureOutput()?.AddMixerInput(new ClipProvider(samples, _mixer!.WaveFormat));
                }
            }
        }
    }

    /// <summary>Stops every sound that is playing (e.g. when the cat leaves the screen).</summary>
    public void StopAll()
    {
        lock (_lock)
        {
            _mixer?.RemoveAllMixerInputs();
        }
    }

    private double Between((double Min, double Max) range) => range.Min + (_rng.NextDouble() * (range.Max - range.Min));

    private MixingSampleProvider? EnsureOutput()
    {
        if (_mixer is not null || _outputFailed)
        {
            return _mixer;
        }

        try
        {
            var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(OutputRate, 1)) { ReadFully = true };
            _volume = new VolumeSampleProvider(mixer) { Volume = (float)Math.Clamp(_settings.Current.CatSoundVolume, 0, 1) };
            _output = new WaveOutEvent { DesiredLatency = 120 };
            _output.Init(_volume);
            _output.Play();
            _mixer = mixer;
        }
        catch (Exception ex) when (ex is NAudio.MmException or InvalidOperationException)
        {
            _outputFailed = true;
            UnavailableReason = "No audio output device: " + ex.Message;
            LogOutputFailed(ex);
            _output?.Dispose();
            _output = null;
        }

        return _mixer;
    }

    private Task<CatVoiceLibrary?> LibraryAsync()
    {
        var path = GameCatalogService.ResolvePackagePath(_settings.Current);
        lock (_lock)
        {
            if (_loading is null || _loadedPath != path)
            {
                _loadedPath = path;
                _loading = Task.Run(() => Load(path));
            }

            return _loading;
        }
    }

    private CatVoiceLibrary? Load(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            UnavailableReason = "Mewgenics installation (resources.gpak) not found.";
            return null;
        }

        try
        {
            return new CatVoiceLibrary(GpakArchive.Open(path));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            UnavailableReason = "Could not read the cat voices: " + ex.Message;
            LogLoadFailed(ex, path);
            return null;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _output?.Stop();
            _output?.Dispose();
            _output = null;
            _mixer = null;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not load cat voices from {Path}")]
    private partial void LogLoadFailed(Exception ex, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No audio output")]
    private partial void LogOutputFailed(Exception ex);

    /// <summary>A decoded sound played once.</summary>
    private sealed class ClipProvider(float[] samples, WaveFormat format) : ISampleProvider
    {
        private int _pos;

        public WaveFormat WaveFormat { get; } = format;

        public int Read(float[] buffer, int offset, int count)
        {
            var n = Math.Min(count, samples.Length - _pos);
            Array.Copy(samples, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }
    }
}
