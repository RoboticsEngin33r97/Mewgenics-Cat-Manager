using System.Collections.Concurrent;
using System.Globalization;

namespace CatManager.GameData.Audio;

/// <summary>Decoded mono or multi-channel audio, samples interleaved in −1…1.</summary>
public sealed record AudioClip(float[] Samples, int SampleRate, int Channels)
{
    public double Seconds => Channels == 0 || SampleRate == 0 ? 0 : (double)Samples.Length / Channels / SampleRate;
}

/// <summary>A sound group of a voice (e.g. Normal, Purr): one file is picked at random when it plays.</summary>
/// <param name="Pitch">The group's own pitch range (<c>pitch</c> or <c>pitch_range</c>), 1 when not set.</param>
/// <param name="Volume">The group's own volume range, 1 when not set.</param>
public sealed record VoiceGroup(string Name, IReadOnlyList<string> Files, (double Min, double Max) Pitch, (double Min, double Max) Volume);

/// <summary>A cat voice set from audio/voices/&lt;name&gt;.gon.</summary>
public sealed record CatVoice(string Name, string Folder, IReadOnlyDictionary<string, VoiceGroup> Groups)
{
    public VoiceGroup? Group(string name) => Groups.GetValueOrDefault(name);
}

/// <summary>
/// The cats' voices from the user's own game installation (audio/voices). Nothing is bundled. A cat's save record names
/// its voice set and a pitch; the group files are the game's own WAV recordings.
/// </summary>
public sealed class CatVoiceLibrary
{
    public const string Root = "audio/voices/";
    private readonly GpakArchive _gpak;
    private readonly ConcurrentDictionary<string, CatVoice?> _voices = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, AudioClip?> _clips = new(StringComparer.OrdinalIgnoreCase);

    public CatVoiceLibrary(GpakArchive gpak)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        _gpak = gpak;
        VoiceNames = [.. gpak.EntryNames
            .Where(n => n.StartsWith(Root, StringComparison.Ordinal) && n.EndsWith(".gon", StringComparison.Ordinal) && n.IndexOf('/', Root.Length) < 0)
            .Select(n => n[Root.Length..^4])
            .Where(n => n != "voice_template")
            .Order(StringComparer.Ordinal)];
    }

    public IReadOnlyList<string> VoiceNames { get; }

    private GameSoundBank? _effects;
    private bool _effectsRead;
    private readonly Lock _effectsLock = new();

    /// <summary>The game's effect sounds (audio/combat_sfx.gon), which also hold the sounds tied to cat animations; null when unreadable.</summary>
    public GameSoundBank? Effects
    {
        get
        {
            lock (_effectsLock)
            {
                if (!_effectsRead)
                {
                    try
                    {
                        _effects = _gpak.Contains(EffectsFile) ? GameSoundBank.Parse(_gpak.ReadText(EffectsFile)) : null;
                    }
                    catch (FormatException)
                    {
                        _effects = null;
                    }

                    _effectsRead = true;
                }

                return _effects;
            }
        }
    }

    public const string EffectsFile = "audio/combat_sfx.gon";

    /// <summary>The voice set, or null when the game has no such voice (or it cannot be read).</summary>
    public CatVoice? Voice(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _voices.GetOrAdd(name, n =>
        {
            var entry = Root + n + ".gon";
            if (!_gpak.Contains(entry))
            {
                return null;
            }

            try
            {
                return Parse(n, _gpak.ReadText(entry));
            }
            catch (FormatException)
            {
                return null;
            }
        });
    }

    /// <summary>Parses a voice file. Preprocessor lines of the game's sound files (#include, #define, #NAME) are skipped.</summary>
    public static CatVoice Parse(string name, string text)
    {
        var root = GonParser.Parse(StripPreprocessor(text));
        var folder = root.Str("Folder") ?? "voices/" + name;
        var groups = new Dictionary<string, VoiceGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in root.Obj("SoundEffectGroups")?.Entries ?? [])
        {
            if (value is not GonObject g || g["files"] is not GonList files)
            {
                continue;
            }

            groups[key] = new VoiceGroup(key, [.. files.Items.OfType<GonScalar>().Select(s => s.Value)], Range(g, "pitch"), Range(g, "volume"));
        }

        return new CatVoice(name, folder, groups);
    }

    /// <summary>Removes the preprocessor lines of the game's sound files (#include, #define … #end, #NAME).</summary>
    public static string StripPreprocessor(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var kept = new List<string>();
        var inDefine = false;
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            var t = line.TrimStart();
            if (t.StartsWith("#define", StringComparison.Ordinal))
            {
                inDefine = true;
                continue;
            }

            if (inDefine)
            {
                inDefine = !t.StartsWith("#end", StringComparison.Ordinal);
                continue;
            }

            if (!t.StartsWith('#'))
            {
                kept.Add(line);
            }
        }

        return string.Join('\n', kept);
    }

    private static (double, double) Range(GonObject g, string key)
    {
        if (g[key + "_range"] is GonList l && l.Items.OfType<GonScalar>().Select(s => Num(s.Value)).ToList() is [double a, double b])
        {
            return (a, b);
        }

        return g.Str(key) is { } v && Num(v) is double x ? (x, x) : (1, 1);
    }

    private static double? Num(string s) =>
        double.TryParse(s.Trim().TrimEnd(','), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>The decoded file of a voice group, cached; null when missing or in an unsupported format.</summary>
    public AudioClip? Clip(CatVoice voice, string file)
    {
        ArgumentNullException.ThrowIfNull(voice);
        return Clip(voice.Folder, file);
    }

    /// <summary>A file of a sound folder under audio/ (e.g. combat_sfx), decoded and cached; null when missing or unsupported.</summary>
    public AudioClip? Clip(string folder, string file)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var entry = "audio/" + folder.Trim('/') + "/" + file;
        return _clips.GetOrAdd(entry, e =>
        {
            if (!_gpak.Contains(e))
            {
                return null;
            }

            try
            {
                return WavReader.Read(_gpak.Read(e));
            }
            catch (InvalidDataException)
            {
                return null;
            }
        });
    }
}

/// <summary>Reads RIFF/WAVE files with PCM (8, 16, 24 or 32 bit) or 32-bit float samples.</summary>
public static class WavReader
{
    public static AudioClip Read(byte[] wav)
    {
        ArgumentNullException.ThrowIfNull(wav);
        if (wav.Length < 12 || wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F' || wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E')
        {
            throw new InvalidDataException("Not a RIFF/WAVE file.");
        }

        int format = 0, channels = 0, rate = 0, bits = 0;
        var pos = 12;
        while (pos + 8 <= wav.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
            var size = BitConverter.ToInt32(wav, pos + 4);
            var body = pos + 8;
            if (size < 0 || body + size > wav.Length)
            {
                size = wav.Length - body;
            }

            if (id == "fmt " && size >= 16)
            {
                format = BitConverter.ToUInt16(wav, body);
                channels = BitConverter.ToUInt16(wav, body + 2);
                rate = BitConverter.ToInt32(wav, body + 4);
                bits = BitConverter.ToUInt16(wav, body + 14);
                if (format == 0xFFFE && size >= 26)
                {
                    format = BitConverter.ToUInt16(wav, body + 24); // WAVE_FORMAT_EXTENSIBLE sub-format
                }
            }
            else if (id == "data")
            {
                if (channels <= 0 || rate <= 0)
                {
                    throw new InvalidDataException("WAV data before its format.");
                }

                return new AudioClip(Decode(wav.AsSpan(body, size), format, bits), rate, channels);
            }

            pos = body + size + (size & 1);
        }

        throw new InvalidDataException("WAV without data.");
    }

    private static float[] Decode(ReadOnlySpan<byte> data, int format, int bits)
    {
        switch (format, bits)
        {
            case (1, 16):
            {
                var s = new float[data.Length / 2];
                for (var i = 0; i < s.Length; i++)
                {
                    s[i] = BitConverter.ToInt16(data[(2 * i)..]) / 32768f;
                }

                return s;
            }

            case (1, 8):
            {
                var s = new float[data.Length];
                for (var i = 0; i < s.Length; i++)
                {
                    s[i] = (data[i] - 128) / 128f;
                }

                return s;
            }

            case (1, 24):
            {
                var s = new float[data.Length / 3];
                for (var i = 0; i < s.Length; i++)
                {
                    var v = data[3 * i] | (data[(3 * i) + 1] << 8) | (data[(3 * i) + 2] << 16);
                    s[i] = ((v << 8) >> 8) / 8388608f;
                }

                return s;
            }

            case (1, 32):
            {
                var s = new float[data.Length / 4];
                for (var i = 0; i < s.Length; i++)
                {
                    s[i] = BitConverter.ToInt32(data[(4 * i)..]) / 2147483648f;
                }

                return s;
            }

            case (3, 32):
            {
                var s = new float[data.Length / 4];
                for (var i = 0; i < s.Length; i++)
                {
                    s[i] = BitConverter.ToSingle(data[(4 * i)..]);
                }

                return s;
            }

            default:
                throw new InvalidDataException($"Unsupported WAV format {format} with {bits} bits.");
        }
    }
}
