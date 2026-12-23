using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.SaveParser;
using CatManager.Skia;
using CatManager.Sync;

namespace CatManager.Phone;

/// <summary>What the phone has: the save it last got from the computer, and the game's art and sounds, all from the encrypted files.</summary>
internal sealed class PhoneCats
{
    /// <summary>Private to the app, invisible to file managers, and never backed up by Android.</summary>
    private static string Folder => Path.Combine(global::Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath, "cats");

    public PhoneLibrary Library { get; } = new(Folder, PhoneKey.Get(Folder));

    /// <summary>Null before the first sync.</summary>
    public ColonyModel? Colony { get; private set; }

    /// <summary>Kittens of two cats of <see cref="Colony"/>; null before the first sync.</summary>
    public PairPlanner? Planner { get; private set; }

    /// <summary>Null without the game's files.</summary>
    public CatDrawings? Drawings { get; private set; }
    public CatSounds? Sounds { get; private set; }
    public GameSoundBank? Effects { get; private set; }

    /// <summary>Why cats cannot be drawn although the game's files are here; null when all is well.</summary>
    public string? ArtProblem { get; private set; }

    private IGameCatalog _catalog = new EmptyGameCatalog("The game's files are not on the phone.");
    private string? _loadedSave;
    private (string? Version, int Files, string Language) _loadedGame;

    /// <summary>Reads what is new since the last call. Takes seconds the first time: call it off the UI thread.</summary>
    /// <returns>True when something changed.</returns>
    public async Task<bool> LoadAsync()
    {
        var key = Library.OpenSave;
        var save = key is null ? null : Library.Save(key);
        var game = Library.Game;
        var gameNow = game is null ? default : (Library.GameVersion, game.EntryNames.Count, Library.Language);
        if (save?.Version == _loadedSave && gameNow == _loadedGame)
        {
            return false;
        }

        if (gameNow != _loadedGame)
        {
            LoadGame(game);
            _loadedGame = gameNow;
        }

        Colony = save is null ? null : ColonyModel.Build(await ReadAsync(save.Data).ConfigureAwait(false), _catalog);
        Planner = Colony is null ? null : new PairPlanner(Colony);
        _loadedSave = save?.Version;
        return true;
    }

    private void LoadGame(GpakArchive? game)
    {
        ArtProblem = null;
        (Drawings, Sounds, Effects) = (null, null, null);
        _catalog = new EmptyGameCatalog("The game's files are not on the phone.");
        if (game is null)
        {
            return;
        }

        try
        {
            _catalog = GameCatalog.Load(game, Library.Language);
            Drawings = CatDrawings.Load(game);
            var voices = new CatVoiceLibrary(game);
            Effects = voices.Effects;
            Sounds = new CatSounds(voices, new Random());
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidDataException)
        {
            ArtProblem = "Some game files are still missing. Sync again at home.";
        }
    }

    /// <summary>SQLite needs a file, so the save (not game data) lies in the app's private cache while it is read.</summary>
    private static async Task<SaveSnapshot> ReadAsync(byte[] data)
    {
        var file = Path.Combine(FileSystem.CacheDirectory, "open.sqlite");
        try
        {
            await File.WriteAllBytesAsync(file, data).ConfigureAwait(false);
            return await new SaveFileReader().ReadAsync(file).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>Whether cats are drawn in the colours of their class instead of their own, as the desktop's button does.</summary>
    public bool ClassColours
    {
        get => Preferences.Default.Get(nameof(ClassColours), false);
        set => Preferences.Default.Set(nameof(ClassColours), value);
    }

    /// <summary>How to draw a cat.</summary>
    public CatAppearance LookOf(CatRecord cat) => ClassColours ? CatManager.GameData.CatArt.ClassColours.Of(cat, _catalog) : cat.Appearance;

    /// <summary>Draws a cat's face, for an <see cref="ArtView"/>; null without the game's files.</summary>
    public Func<SkiaSharp.SKPicture?>? Face(CatOverview cat)
    {
        if (Drawings is not { } drawings)
        {
            return null;
        }

        var look = LookOf(cat.Record);
        return () => drawings.Face(look);
    }

    /// <summary>The user's notes on a cat of the open save.</summary>
    public CatNotes Notes(CatId id) => Library.OpenSave is { } key ? Library.Notes(key, id.Value) : CatNotes.Empty;
}
