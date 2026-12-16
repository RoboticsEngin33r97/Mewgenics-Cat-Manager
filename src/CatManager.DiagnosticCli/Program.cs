using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.SaveParser;
using CatManager.SaveParser.Discovery;
using Microsoft.Extensions.Logging;

// catmanager-diag: read-only diagnostic tool for Mewgenics saves (Phase 2 deliverable).
//   list                         where it looked and which saves it found
//   summary <save>               counts, versions and every parse issue
//   export  <save> [--out file]  every parsed cat and structure as JSON (default: out/<save name>.json)

using var loggerFactory = LoggerFactory.Create(b => b.AddSimpleConsole(o => o.SingleLine = true)
    .AddFilter(level => level >= LogLevel.Information)
    .SetMinimumLevel(LogLevel.Information));

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine("""
        catmanager-diag list
        catmanager-diag summary <save.sav>
        catmanager-diag export  <save.sav> [--out file.json]

        The save is never modified: it is copied to a temporary folder and read from there.
        """);
    return 0;
}

try
{
    switch (args[0])
    {
        case "list":
            return List();
        case "summary" when args.Length >= 2:
            return Summary(await Read(args[1]));
        case "export" when args.Length >= 2:
            var outIndex = Array.IndexOf(args, "--out");
            var outPath = outIndex > 0 && outIndex + 1 < args.Length
                ? args[outIndex + 1]
                : Path.Combine("out", Path.GetFileNameWithoutExtension(args[1]) + ".json");
            return Export(await Read(args[1]), outPath);
        default:
            Console.Error.WriteLine($"Unknown command or missing argument: {string.Join(' ', args)}");
            return 2;
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CatManager.SaveParser.Binary.SaveFormatException or Microsoft.Data.Sqlite.SqliteException)
{
    Console.Error.WriteLine($"Could not read the save: {ex.Message}");
    return 1;
}

async Task<SaveSnapshot> Read(string path)
    => await new SaveFileReader(loggerFactory.CreateLogger<SaveFileReader>()).ReadAsync(path);

static int List()
{
    var r = SaveLocator.Discover();
    Console.WriteLine("Steam roots:     " + Joined(r.SteamRoots));
    Console.WriteLine("Steam libraries: " + Joined(r.SteamLibraries));
    Console.WriteLine("Save folders:    " + Joined(r.SaveRoots));
    Console.WriteLine("resources.gpak:  " + (r.GamePackagePath ?? "not found"));
    Console.WriteLine($"Saves ({r.Saves.Count}):");
    foreach (var s in r.Saves)
    {
        Console.WriteLine($"  {s.Path}");
        Console.WriteLine($"     account {s.AccountName ?? "?"} ({s.SteamId}), modified {s.LastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm}{(s.IsTest ? ", test slot" : "")}");
    }

    return 0;

    static string Joined(IReadOnlyList<string> l) => l.Count == 0 ? "not found" : string.Join("; ", l);
}

static int Summary(SaveSnapshot s)
{
    var inv = CultureInfo.InvariantCulture;
    var v = s.Version;
    Console.WriteLine($"File:      {s.File.Path} ({s.File.Length} bytes, SHA-256 {s.File.Sha256[..16]}…)");
    Console.WriteLine($"Game:      {v.GameVersionString ?? "?"}  cat records v{string.Join(",", v.CatRecordVersions)}  house_state v{v.HouseStateVersion?.ToString(inv) ?? "?"}  adventure_state v{v.AdventureStateVersion?.ToString(inv) ?? "-"}  supported: {(v.IsSupported ? "yes" : "NO")}");
    Console.WriteLine($"Day:       {s.CurrentDay?.ToString(inv) ?? "unknown"}");
    var statuses = s.Cats.Values.Select(c => Whereabouts(s, c).Status).GroupBy(x => x).OrderBy(g => g.Key)
        .Select(g => $"{g.Key} {g.Count()}");
    Console.WriteLine($"Cats:      {s.Cats.Count}  ({string.Join(", ", statuses)})");
    if (s.Pedigree is { } p)
    {
        var missing = p.Entries.Keys.Count(k => !s.Cats.ContainsKey(k));
        Console.WriteLine($"Pedigree:  {p.Entries.Count} entries ({p.Entries.Values.Count(e => e.IsFounder)} founders, {missing} without a cat record), {p.PairMemo.Count} memoised pairs, {p.AccessibleCats.Count} accessible");
    }

    Console.WriteLine($"Adventure: {(s.Adventure is null ? "none" : string.Join(", ", s.Adventure.Members))}");
    Console.WriteLine($"Furniture: {s.Furniture.Count} pieces");
    var errors = s.Issues.Count(i => i.Severity == ParseSeverity.Error);
    Console.WriteLine($"Issues:    {errors} errors, {s.Issues.Count - errors} warnings");
    foreach (var i in s.Issues)
    {
        Console.WriteLine($"  [{i.Severity}] {i.Scope}{(i.Key is null ? "" : " " + i.Key)}: {i.Message}");
    }

    return errors == 0 ? 0 : 3;
}

static int Export(SaveSnapshot s, string outPath)
{
    var options = new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() },
    };

    var export = new
    {
        tool = "catmanager-diag",
        s.File,
        s.Version,
        s.ReadAtUtc,
        s.CurrentDay,
        s.Issues,
        Cats = s.Cats.Values.OrderBy(c => c.Id).Select(c =>
        {
            var w = Whereabouts(s, c);
            PedigreeEntry? pe = null;
            s.Pedigree?.Entries.TryGetValue(c.Id, out pe);
            return new
            {
                Derived = new
                {
                    w.Status,
                    w.Room,
                    w.DepartedTo,
                    w.DeathCause,
                    ParentA = pe?.ParentA,
                    ParentB = pe?.ParentB,
                    PedigreeKnown = pe is not null,
                    AgeDays = s.CurrentDay is { } d ? d - c.Birthday : (long?)null,
                    CurrentStats = c.Stats.Current,
                },
                Record = c,
            };
        }),
        Pedigree = s.Pedigree is null ? null : new
        {
            Entries = s.Pedigree.Entries.Values.OrderBy(e => e.Child),
            s.Pedigree.PairMemo,
            AccessibleCats = s.Pedigree.AccessibleCats.Order(),
        },
        s.House,
        s.Adventure,
        s.Furniture,
        Properties = s.Properties.Values.OrderBy(p => p.Key, StringComparer.Ordinal),
    };

    var dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
    if (!string.IsNullOrEmpty(dir))
    {
        Directory.CreateDirectory(dir);
    }

    File.WriteAllText(outPath, JsonSerializer.Serialize(export, options));
    Console.WriteLine($"Wrote {s.Cats.Count} cats to {Path.GetFullPath(outPath)}");
    return 0;
}

static CatWhereabouts Whereabouts(SaveSnapshot s, CatRecord c)
{
    var room = s.House.FirstOrDefault(h => h.Cat == c.Id)?.Room;
    var inParty = s.Adventure?.Members.Contains(c.Id) ?? false;
    return CatStatusResolver.Resolve(c, room, inParty);
}
