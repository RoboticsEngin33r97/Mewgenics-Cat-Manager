using CatManager.Core.Abstractions;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Infrastructure;
using CatManager.Sync;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace CatManager.WPF.Services;

/// <summary>
/// Holds the loaded colony and the user's metadata for it. Loading never touches the original save
/// (see SaveFileReader). Metadata is keyed by campaign so it survives reloads.
/// </summary>
public sealed partial class ColonyService(
    ISaveReader reader,
    IUserMetadataStore metadataStore,
    GameCatalogService catalogs,
    SettingsService settings,
    ILogger<ColonyService> logger) : ObservableObject, ICatMetadataLookup
{
    private Dictionary<CatId, CatUserMetadata> _metadata = [];

    /// <summary>Wright kinship and inbreeding for the loaded colony, recomputed from parentage. Set before <see cref="Colony"/>.</summary>
    public CatManager.Breeding.Genetics.KinshipCalculator? Kinship { get; private set; }

    /// <summary>Room stats worked out from the loaded save's furniture (BREEDING_FORMULAS.md §15).</summary>
    public CatManager.Breeding.Rooms.HouseRooms? Rooms { get; private set; }

    [ObservableProperty]
    public partial ColonyModel? Colony { get; private set; }

    [ObservableProperty]
    public partial string? SavePath { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    public partial string? LoadError { get; private set; }

    public string? SaveKey => SavePath is null ? null : AppPaths.SaveKey(SavePath);

    /// <summary>Raised after the user's metadata for a cat changed.</summary>
    public event EventHandler<CatId>? MetadataChanged;

    public async Task<bool> LoadAsync(string path, CancellationToken ct = default)
    {
        IsLoading = true;
        LoadError = null;
        try
        {
            var catalogTask = catalogs.GetAsync(settings.Current);
            var snapshot = await reader.ReadAsync(path, ct);
            var catalog = await catalogTask;
            var key = AppPaths.SaveKey(path);
            var meta = await LoadMetadataAsync(key, ct);
            var colony = await Task.Run(() => ColonyModel.Build(snapshot, catalog), ct);
            var kinship = await Task.Run(() => new CatManager.Breeding.Genetics.KinshipCalculator(snapshot.Pedigree), ct);

            _metadata = meta.ToDictionary();
            SavePath = path;
            Kinship = kinship;
            Rooms = CatManager.Breeding.Rooms.RoomCalculator.Compute(snapshot, catalog);
            Colony = colony;
            settings.Update(s => s with { LastSavePath = path });
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException
                                   or FormatException or ArgumentException or IndexOutOfRangeException or OverflowException or NotSupportedException
                                   or CatManager.SaveParser.Binary.SaveFormatException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogLoadFailed(ex, path);
            LoadError = ex.Message;
            return false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Why the notes, tags and favourites could not be read; the save is then shown without them.</summary>
    [ObservableProperty]
    public partial string? MetadataError { get; private set; }

    private async Task<IReadOnlyDictionary<CatId, CatUserMetadata>> LoadMetadataAsync(string key, CancellationToken ct)
    {
        try
        {
            var meta = await metadataStore.LoadAsync(key, ct);
            MetadataError = null;
            return meta;
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            LogMetadataFailed(ex, AppPaths.DataDirectory);
            MetadataError = $"Your notes, tags and favourites could not be read ({ex.Message}). The save is shown without them; the file in {AppPaths.DataDirectory} is left as it is.";
            return new Dictionary<CatId, CatUserMetadata>();
        }
    }

    public Task<bool> ReloadAsync() => SavePath is null ? Task.FromResult(false) : LoadAsync(SavePath);

    /// <summary>Tells every page to rebuild from the loaded colony (e.g. after the cat colours were switched); the save is not reread.</summary>
    public void Refresh() => OnPropertyChanged(nameof(Colony));

    public CatUserMetadata MetadataOf(CatId id) => _metadata.TryGetValue(id, out var m) ? m : CatUserMetadata.Empty(id);

    public bool IsFavorite(CatId id) => MetadataOf(id).IsFavorite;

    public IReadOnlyCollection<string> TagsOf(CatId id) => MetadataOf(id).Tags;

    public IEnumerable<string> AllTags => _metadata.Values.SelectMany(m => m.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    public async Task UpdateMetadataAsync(CatUserMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (SaveKey is not { } key)
        {
            return;
        }

        await metadataStore.SaveAsync(key, metadata);
        _metadata[metadata.Cat] = metadata with { UpdatedUtc = DateTimeOffset.UtcNow };
        MetadataChanged?.Invoke(this, metadata.Cat);
    }

    /// <summary>
    /// Merges notes edited on a phone into those of a campaign, open or not, and returns all of that campaign's notes.
    /// Call on the UI thread.
    /// </summary>
    public async Task<Dictionary<long, CatNotes>> MergeFromPhoneAsync(string saveKey, IReadOnlyList<NotesEdit> edits, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var stored = (await metadataStore.LoadAsync(saveKey, ct)).ToDictionary();
        foreach (var e in edits)
        {
            var id = new CatId(e.Cat);
            var now = saveKey == SaveKey ? MetadataOf(id) : stored.GetValueOrDefault(id) ?? CatUserMetadata.Empty(id);
            var mine = new CatNotes(now.Note, now.Tags, now.IsFavorite);
            var merged = NotesMerge.Merge(e.Common, mine, e.Phone);
            if (merged.SameAs(mine))
            {
                continue;
            }

            var next = now with { Note = merged.Note, Tags = merged.Tags, IsFavorite = merged.Favorite };
            stored[id] = next;
            if (saveKey == SaveKey)
            {
                await UpdateMetadataAsync(next);
            }
            else
            {
                await metadataStore.SaveAsync(saveKey, next, ct);
            }
        }

        return stored.ToDictionary(m => m.Key.Value, m => new CatNotes(m.Value.Note, m.Value.Tags, m.Value.IsFavorite));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not read the user metadata in {Directory}")]
    private partial void LogMetadataFailed(Exception ex, string directory);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not load save {Path}")]
    private partial void LogLoadFailed(Exception ex, string path);
}
