using System.Globalization;
using NVorbis;

namespace CatManager.GameData.Audio;

/// <summary>A song of the game's radio.</summary>
/// <param name="Id">The game's id (file name without extension), e.g. "ballad_of_d_claude".</param>
/// <param name="Title">The id written as a title; the game's data has no display names for its songs.</param>
/// <param name="Locked">True for songs the game unlocks later (radio.gon <c>locked</c> list); false for the starting songs.</param>
/// <param name="Entry">The song's resources.gpak entry.</param>
public sealed record RadioSong(string Id, string Title, bool Locked, string Entry);

/// <summary>
/// The game's radio songs (audio/music/radio.gon and audio/music/radio/songs/*.ogg). A song is decoded straight from its
/// compressed bytes in memory while it plays: nothing is written to disk and the decoded music is never kept whole.
/// </summary>
public sealed class RadioLibrary
{
    public const string RadioFile = "audio/music/radio.gon";
    public const string SongFolder = "audio/music/radio/songs/";

    private readonly GpakArchive? _gpak;

    private RadioLibrary(GpakArchive? gpak, IReadOnlyList<RadioSong> songs)
    {
        _gpak = gpak;
        Songs = songs;
    }

    /// <summary>Starting songs first, then the songs the game unlocks later; each in the game's order.</summary>
    public IReadOnlyList<RadioSong> Songs { get; }

    /// <summary>Reads the radio's songs from the installed game; null when the game has no radio file.</summary>
    public static RadioLibrary? Load(GpakArchive gpak)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        return gpak.Contains(RadioFile) ? new RadioLibrary(gpak, Parse(gpak.ReadText(RadioFile), gpak.Contains)) : null;
    }

    /// <summary>
    /// The songs of radio.gon: the <c>all</c> list (commented-out names are the locked ones) and the <c>locked</c> list,
    /// keeping only songs whose file exists.
    /// </summary>
    public static IReadOnlyList<RadioSong> Parse(string radioGon, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(exists);
        var root = GonParser.Parse(radioGon);
        var songs = new List<RadioSong>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string key, bool locked)
        {
            foreach (var id in (root[key] as GonList)?.Items.OfType<GonScalar>().Select(s => s.Value) ?? [])
            {
                var entry = SongFolder + id + ".ogg";
                if (seen.Add(id) && exists(entry))
                {
                    songs.Add(new RadioSong(id, Title(id), locked, entry));
                }
            }
        }

        Add("all", locked: false);
        Add("locked", locked: true);
        return songs;
    }

    /// <summary>"ballad_of_d_claude" → "Ballad of D Claude"; a trailing version tag ("_v1") is dropped.</summary>
    public static string Title(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        string[] small = ["a", "an", "and", "of", "the", "in", "on", "my", "to", "with"];
        var words = id.Split('_', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count > 1 && words[^1].Length > 1 && words[^1][0] == 'v' && words[^1][1..].All(char.IsDigit))
        {
            words.RemoveAt(words.Count - 1);
        }

        return string.Join(' ', words.Select((w, i) => i > 0 && small.Contains(w)
            ? w
            : char.ToUpper(w[0], CultureInfo.InvariantCulture) + w[1..]));
    }

    /// <summary>Opens a song for playing: its compressed bytes are read into memory and decoded as they are played.</summary>
    public RadioPlayback Open(RadioSong song)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (_gpak is null)
        {
            throw new InvalidOperationException("No game package.");
        }

        return new RadioPlayback(new MemoryStream(_gpak.Read(song.Entry), writable: false));
    }
}

/// <summary>A playing song: Ogg Vorbis decoded on demand from bytes in memory (interleaved float samples).</summary>
public sealed class RadioPlayback : IDisposable
{
    private readonly VorbisReader _reader;

    public RadioPlayback(Stream ogg)
    {
        _reader = new VorbisReader(ogg, closeOnDispose: true);
    }

    public int SampleRate => _reader.SampleRate;
    public int Channels => _reader.Channels;
    public TimeSpan Duration => _reader.TotalTime;

    public TimeSpan Position
    {
        get => _reader.TimePosition;
        set => _reader.TimePosition = value < TimeSpan.Zero ? TimeSpan.Zero : value > Duration ? Duration : value;
    }

    /// <summary>Decodes up to <paramref name="count"/> samples; 0 at the end of the song.</summary>
    public int Read(float[] buffer, int offset, int count) => _reader.ReadSamples(buffer, offset, count);

    public void Dispose() => _reader.Dispose();
}
