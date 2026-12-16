using System.Globalization;
using System.Text.Json;
using CatManager.Core.Abstractions;
using CatManager.Core.Models;
using Microsoft.Data.Sqlite;

namespace CatManager.Infrastructure;

/// <summary>User metadata in the application's own SQLite database (never the game's).</summary>
public sealed class SqliteUserMetadataStore : IUserMetadataStore, IDisposable
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;

    public SqliteUserMetadataStore(string? databasePath = null)
    {
        var path = databasePath ?? AppPaths.UserDatabase;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        if (!_initialized)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS cat_metadata (
                    save_key   TEXT NOT NULL,
                    cat_id     INTEGER NOT NULL,
                    note       TEXT NOT NULL DEFAULT '',
                    tags_json  TEXT NOT NULL DEFAULT '[]',
                    favorite   INTEGER NOT NULL DEFAULT 0,
                    updated    TEXT NOT NULL,
                    PRIMARY KEY (save_key, cat_id)
                );
                PRAGMA user_version = 1;
                """;
            cmd.ExecuteNonQuery();
            _initialized = true;
        }

        return c;
    }

    public async Task<IReadOnlyDictionary<CatId, CatUserMetadata>> LoadAsync(string saveKey, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT cat_id, note, tags_json, favorite, updated FROM cat_metadata WHERE save_key = $k";
            cmd.Parameters.AddWithValue("$k", saveKey);
            using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            var result = new Dictionary<CatId, CatUserMetadata>();
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var id = new CatId(r.GetInt64(0));
                var tags = JsonSerializer.Deserialize<List<string>>(r.GetString(2)) ?? [];
                result[id] = new CatUserMetadata(id, r.GetString(1), tags, r.GetInt64(3) != 0,
                    DateTimeOffset.Parse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    public async Task SaveAsync(string saveKey, CatUserMetadata metadata, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            var tags = metadata.Tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (metadata.Note.Length == 0 && tags.Count == 0 && !metadata.IsFavorite)
            {
                cmd.CommandText = "DELETE FROM cat_metadata WHERE save_key = $k AND cat_id = $id";
            }
            else
            {
                cmd.CommandText = """
                    INSERT INTO cat_metadata (save_key, cat_id, note, tags_json, favorite, updated)
                    VALUES ($k, $id, $note, $tags, $fav, $updated)
                    ON CONFLICT(save_key, cat_id) DO UPDATE SET note = $note, tags_json = $tags, favorite = $fav, updated = $updated
                    """;
                cmd.Parameters.AddWithValue("$note", metadata.Note);
                cmd.Parameters.AddWithValue("$tags", JsonSerializer.Serialize(tags));
                cmd.Parameters.AddWithValue("$fav", metadata.IsFavorite ? 1 : 0);
                cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            }

            cmd.Parameters.AddWithValue("$k", saveKey);
            cmd.Parameters.AddWithValue("$id", metadata.Cat.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}
