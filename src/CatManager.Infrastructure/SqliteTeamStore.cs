using System.Text.Json;
using CatManager.Core.Abstractions;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using Microsoft.Data.Sqlite;

namespace CatManager.Infrastructure;

/// <summary>The teams seen so far, in the application's own SQLite database (never the game's).</summary>
public sealed class SqliteTeamStore : ITeamStore
{
    private readonly string _connectionString;

    public SqliteTeamStore(string? databasePath = null)
    {
        var path = databasePath ?? AppPaths.UserDatabase;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();
    }

    private sealed record StoredCat(long Id, ulong Entropy);

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS teams (
                save_key   TEXT NOT NULL,
                name       TEXT NOT NULL,
                cats_json  TEXT NOT NULL,
                day        INTEGER,
                PRIMARY KEY (save_key, name, cats_json)
            );
            """;
        cmd.ExecuteNonQuery();
        return c;
    }

    public async Task<IReadOnlyList<TeamSighting>> LoadAsync(string saveKey, CancellationToken ct = default)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name, cats_json, day FROM teams WHERE save_key = $k ORDER BY day, rowid";
        cmd.Parameters.AddWithValue("$k", saveKey);
        using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var teams = new List<TeamSighting>();
        while (await r.ReadAsync(ct).ConfigureAwait(false))
        {
            var name = r.GetString(0);
            var cats = JsonSerializer.Deserialize<List<StoredCat>>(r.GetString(1)) ?? [];
            teams.Add(new TeamSighting(name.Length == 0 ? null : name, [.. cats.Select(x => (new CatId(x.Id), x.Entropy))], r.IsDBNull(2) ? null : r.GetInt64(2)));
        }

        return teams;
    }

    public async Task AddAsync(string saveKey, IEnumerable<TeamSighting> teams, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(teams);
        using var c = Open();
        using var tx = c.BeginTransaction();
        foreach (var t in teams)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO teams (save_key, name, cats_json, day) VALUES ($k, $name, $cats, $day)
                ON CONFLICT(save_key, name, cats_json) DO UPDATE SET day = excluded.day
                WHERE excluded.day IS NOT NULL AND (day IS NULL OR excluded.day < day)
                """;
            cmd.Parameters.AddWithValue("$k", saveKey);
            cmd.Parameters.AddWithValue("$name", t.Name ?? "");
            cmd.Parameters.AddWithValue("$cats", JsonSerializer.Serialize(t.Cats.Select(x => new StoredCat(x.Id.Value, x.Entropy))));
            cmd.Parameters.AddWithValue("$day", (object?)t.Day ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }
}
