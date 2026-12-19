using System.Diagnostics;
using CatManager.Core.Abstractions;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser.Binary;
using CatManager.SaveParser.Records;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatManager.SaveParser;

/// <summary>
/// Reads a Mewgenics save (an SQLite database) into a <see cref="SaveSnapshot"/>.
/// The original file is never opened for writing: a private copy is made first (<see cref="SaveWorkingCopy"/>).
/// A broken record is skipped and reported in <see cref="SaveSnapshot.Issues"/>; it never aborts the whole read.
/// </summary>
public sealed partial class SaveFileReader : ISaveReader
{
    /// <summary>Values of properties.version_string this parser has been checked against.</summary>
    public static readonly IReadOnlySet<string> KnownGameVersions = new HashSet<string>(StringComparer.Ordinal) { "1.1" };

    private readonly ILogger<SaveFileReader> _logger;

    public SaveFileReader(ILogger<SaveFileReader>? logger = null)
    {
        _logger = logger ?? NullLogger<SaveFileReader>.Instance;
    }

    public async Task<SaveSnapshot> ReadAsync(string savePath, CancellationToken cancellationToken = default)
    {
        using var copy = await SaveWorkingCopy.CreateAsync(savePath, ct: cancellationToken).ConfigureAwait(false);
        var sw = Stopwatch.StartNew();
        var snapshot = await Task.Run(() => ReadCopy(copy, cancellationToken), cancellationToken).ConfigureAwait(false);
        LogRead(snapshot.File.Path, snapshot.Cats.Count, snapshot.Issues.Count, sw.ElapsedMilliseconds);
        return snapshot;
    }

    private static SaveSnapshot ReadCopy(SaveWorkingCopy copy, CancellationToken ct)
    {
        var issues = new List<ParseIssue>();
        var mode = copy.HasWal ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadOnly; // only ever the private copy
        var cs = new SqliteConnectionStringBuilder { DataSource = copy.DatabasePath, Mode = mode, Pooling = false }.ToString();
        using var db = new SqliteConnection(cs);
        db.Open();

        var check = Scalar(db, "PRAGMA quick_check") as string;
        if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new SaveFormatException($"SQLite integrity check failed: {check}");
        }

        var tables = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in Rows(db, "SELECT name FROM sqlite_master WHERE type='table'"))
        {
            tables.Add((string)row[0]);
        }

        foreach (var t in new[] { "cats", "files", "properties" })
        {
            if (!tables.Contains(t))
            {
                issues.Add(new ParseIssue(ParseSeverity.Error, "save", t, "table is missing"));
            }
        }

        // An empty slot (no cats yet) legitimately lacks pedigree and house_state.
        var catRows = tables.Contains("cats") ? (long)(Scalar(db, "SELECT count(*) FROM cats") ?? 0L) : 0L;
        var missingSeverity = catRows > 0 ? ParseSeverity.Error : ParseSeverity.Warning;

        ct.ThrowIfCancellationRequested();
        var properties = tables.Contains("properties") ? ReadProperties(db) : new Dictionary<string, SaveProperty>();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (tables.Contains("files"))
        {
            foreach (var row in Rows(db, "SELECT key, data FROM files"))
            {
                if (row[1] is byte[] b)
                {
                    files[(string)row[0]] = b;
                }
            }
        }

        PedigreeData? pedigree = null;
        ulong? pedigreeVersion = null;
        if (files.TryGetValue("pedigree", out var ped))
        {
            pedigree = Try(issues, "pedigree", null, () => PedigreeReader.Read(ped, issues));
            pedigreeVersion = pedigree is null ? null : PedigreeReader.SupportedMapVersion;
        }
        else
        {
            issues.Add(new ParseIssue(missingSeverity, "pedigree", null, "files/pedigree is missing: no parent data"));
        }

        IReadOnlyList<HouseAssignment> house = [];
        uint? houseVersion = null;
        if (files.TryGetValue("house_state", out var hs))
        {
            var parsed = Try(issues, "house_state", null, () => HouseStateReader.Read(hs));
            if (parsed.Cats is not null)
            {
                (houseVersion, house) = (parsed.Version, parsed.Cats);
            }
        }
        else
        {
            issues.Add(new ParseIssue(missingSeverity, "house_state", null, "files/house_state is missing: house membership unknown"));
        }

        IReadOnlyList<NpcProgress> npcs = [];
        if (files.TryGetValue("npc_progress", out var npc))
        {
            npcs = Try(issues, "npc_progress", null, () => NpcProgressReader.Read(npc)) ?? [];
        }

        AdventureParty? adventure = null;
        if (files.TryGetValue("adventure_state", out var adv))
        {
            adventure = Try(issues, "adventure_state", null, () => AdventureStateReader.Read(adv));
        }

        ct.ThrowIfCancellationRequested();
        var cats = new Dictionary<CatId, CatRecord>();
        var versions = new SortedSet<uint>();
        if (tables.Contains("cats"))
        {
            foreach (var row in Rows(db, "SELECT key, data FROM cats ORDER BY key"))
            {
                ct.ThrowIfCancellationRequested();
                var id = new CatId((long)row[0]);
                var cat = Try(issues, "cat", id.ToString(), () =>
                {
                    var (data, framing) = CatBlobDecoder.Decode((byte[])row[1]);
                    if (data.Length >= 4)
                    {
                        versions.Add(BitConverter.ToUInt32(data, 0));
                    }

                    return CatRecordReader.Read(id, data, framing);
                });
                if (cat is not null)
                {
                    cats[id] = cat;
                }
            }
        }

        var furniture = new List<FurniturePlacement>();
        if (tables.Contains("furniture"))
        {
            foreach (var row in Rows(db, "SELECT key, data FROM furniture ORDER BY key"))
            {
                var key = (long)row[0];
                var f = Try(issues, "furniture", key.ToString(System.Globalization.CultureInfo.InvariantCulture), () => FurnitureReader.Read(key, (byte[])row[1]));
                if (f is not null)
                {
                    furniture.Add(f);
                }
            }
        }

        db.Close();
        CrossCheck(cats, pedigree, house, adventure, issues);

        properties.TryGetValue("version_string", out var vs);
        properties.TryGetValue("version_compatability_index", out var vci);
        var gameVersion = vs?.TextValue;
        if (gameVersion is null || !KnownGameVersions.Contains(gameVersion))
        {
            issues.Add(new ParseIssue(ParseSeverity.Warning, "save", "version_string",
                $"game version '{gameVersion ?? "(missing)"}' has not been verified with this parser"));
        }

        var supported = versions.All(CatRecordReader.SupportedVersions.Contains)
                        && pedigree is not null && houseVersion is not null
                        && (adventure is not null || !files.ContainsKey("adventure_state"))
                        && gameVersion is not null && KnownGameVersions.Contains(gameVersion);

        properties.TryGetValue("current_day", out var day);
        return new SaveSnapshot
        {
            File = copy.Info,
            Version = new GameVersionInfo(gameVersion, vci?.IntValue, versions.ToList(), pedigreeVersion, houseVersion, adventure?.FormatVersion, supported),
            ReadAtUtc = DateTimeOffset.UtcNow,
            CurrentDay = day?.IntValue,
            Cats = cats,
            Pedigree = pedigree,
            House = house,
            Adventure = adventure,
            Furniture = furniture,
            Properties = properties,
            Issues = issues,
            NpcProgress = npcs,
        };
    }

    private static void CrossCheck(Dictionary<CatId, CatRecord> cats, PedigreeData? pedigree, IReadOnlyList<HouseAssignment> house, AdventureParty? adventure, List<ParseIssue> issues)
    {
        foreach (var cat in cats.Values)
        {
            issues.AddRange(CatRecordValidator.Validate(cat, pedigree));
        }

        foreach (var h in house.Where(h => !cats.ContainsKey(h.Cat)))
        {
            issues.Add(new ParseIssue(ParseSeverity.Warning, "house_state", h.Cat.ToString(), "house lists a cat that is not in the cats table"));
        }

        if (adventure is not null)
        {
            foreach (var m in adventure.Members)
            {
                if (!cats.TryGetValue(m, out var c))
                {
                    issues.Add(new ParseIssue(ParseSeverity.Warning, "adventure_state", m.ToString(), "party member is not in the cats table"));
                }
                else if (!c.Flags.HasFlag(CatStatusBits.OnAdventure) && !c.Flags.HasFlag(CatStatusBits.Dead))
                {
                    issues.Add(new ParseIssue(ParseSeverity.Warning, "adventure_state", m.ToString(), "party member does not have the OnAdventure flag"));
                }
            }
        }
    }

    private static T? Try<T>(List<ParseIssue> issues, string scope, string? key, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is SaveFormatException or UnsupportedCatVersionException or ArgumentException or InvalidCastException or IndexOutOfRangeException)
        {
            issues.Add(new ParseIssue(ParseSeverity.Error, scope, key, ex.Message));
            return default;
        }
    }

    private static Dictionary<string, SaveProperty> ReadProperties(SqliteConnection db)
    {
        var result = new Dictionary<string, SaveProperty>(StringComparer.Ordinal);
        foreach (var row in Rows(db, "SELECT key, data FROM properties"))
        {
            var key = (string)row[0];
            result[key] = row[1] switch
            {
                long l => new SaveProperty(key, l, null, null, null),
                double d => new SaveProperty(key, null, d, null, null),
                string s => new SaveProperty(key, null, null, s, null),
                byte[] b => new SaveProperty(key, null, null, null, b),
                _ => new SaveProperty(key, null, null, null, null),
            };
        }

        return result;
    }

    private static object? Scalar(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    private static List<object[]> Rows(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var list = new List<object[]>();
        while (reader.Read())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            list.Add(values);
        }

        return list;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Read {Path}: {Cats} cats, {Issues} issues, {Ms} ms")]
    private partial void LogRead(string path, int cats, int issues, long ms);
}
