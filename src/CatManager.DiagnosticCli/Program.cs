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
        catmanager-diag gamedata [resources.gpak]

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
        case "kinship" when args.Length >= 2:
            return await KinshipReport(args[1]);
        case "catart" when args.Length >= 2:
            return await CatArtReport(args[1]);
        case "gamedata":
            return GameDataReport(args.Length >= 2 ? args[1] : null);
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

static int GameDataReport(string? gpakPath)
{
    var path = gpakPath ?? SaveLocator.Discover().GamePackagePath;
    if (path is null)
    {
        Console.Error.WriteLine("resources.gpak not found; pass its path.");
        return 1;
    }

    var sw = System.Diagnostics.Stopwatch.StartNew();
    var catalog = CatManager.GameData.GameCatalog.Load(CatManager.GameData.GpakArchive.Open(path));
    Console.WriteLine($"Loaded {path} in {sw.ElapsedMilliseconds} ms (language {catalog.Language})");
    Console.WriteLine($"Abilities {catalog.AbilityCount}, passives {catalog.PassiveCount}, items {catalog.ItemCount}, mutation entries {catalog.MutationCount}");
    foreach (var issue in catalog.LoadIssues)
    {
        Console.WriteLine("  issue: " + issue);
    }

    Console.WriteLine($"Class Medic      -> {catalog.ClassName("Medic")}");
    Console.WriteLine($"Ability Surf2    -> {catalog.Ability("Surf2")}");
    Console.WriteLine($"Passive Paranoia -> {catalog.Passive("Paranoia")?.Name} (disorder {catalog.Passive("Paranoia")?.IsDisorder})");
    Console.WriteLine($"Item Pipe        -> {catalog.Item("Pipe")?.Name}");
    foreach (var (g, i) in new[] { (CatManager.Core.GameData.MutationGroup.Body, 301), (CatManager.Core.GameData.MutationGroup.Eyes, -2), (CatManager.Core.GameData.MutationGroup.Head, 900), (CatManager.Core.GameData.MutationGroup.Eyes, 700) })
    {
        var m = catalog.Mutation(g, i);
        Console.WriteLine($"Mutation {g} {i} -> {m?.Label} [{m?.Kind}] {m?.Description} stats: {string.Join(",", m?.StatModifiers.Select(kv => $"{kv.Key}{kv.Value:+0;-0}") ?? [])}");
    }

    return 0;
}

static async Task<int> CatArtReport(string savePath)
{
    var gpakPath = SaveLocator.Discover().GamePackagePath;
    if (gpakPath is null)
    {
        Console.Error.WriteLine("resources.gpak not found.");
        return 1;
    }

    var sw = System.Diagnostics.Stopwatch.StartNew();
    var composer = CatManager.GameData.CatArt.CatArtComposer.Load(CatManager.GameData.GpakArchive.Open(gpakPath));
    Console.WriteLine($"Loaded cat art in {sw.ElapsedMilliseconds} ms; whole-cat pose available: {composer.CanDrawBody}");
    var snapshot = await new CatManager.SaveParser.SaveFileReader().ReadAsync(savePath);
    sw.Restart();
    int faces = 0, bodies = 0;
    foreach (var cat in snapshot.Cats.Values.OrderBy(c => c.Id))
    {
        var look = CatManager.GameData.CatArt.CatLook.From(cat.Appearance);
        var face = composer.Face(look);
        var body = composer.Body(look);
        faces += face is null ? 0 : 1;
        bodies += body is null ? 0 : 1;
        Console.WriteLine($"{cat.Id,4} {cat.Name,-18} face {(face is null ? "-" : CountShapes(face.Root).ToString(System.Globalization.CultureInfo.InvariantCulture)),4}  body {(body is null ? "-" : CountShapes(body.Root).ToString(System.Globalization.CultureInfo.InvariantCulture)),4}  {look}");
    }

    Console.WriteLine($"{faces} faces, {bodies} bodies of {snapshot.Cats.Count} cats in {sw.ElapsedMilliseconds} ms");
    return 0;

    static int CountShapes(CatManager.GameData.CatArt.ArtNode n) => n switch
    {
        CatManager.GameData.CatArt.ArtShape => 1,
        CatManager.GameData.CatArt.ArtGroup g => g.Children.Sum(CountShapes),
        CatManager.GameData.CatArt.ArtClip c => c.Children.Sum(CountShapes),
        _ => 0,
    };
}

static async Task<int> KinshipReport(string savePath)
{
    var snapshot = await new CatManager.SaveParser.SaveFileReader().ReadAsync(savePath);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var kin = new CatManager.Breeding.Genetics.KinshipCalculator(snapshot.Pedigree);
    var v = kin.Validate(snapshot.Cats.Values);
    Console.WriteLine($"Computed in {sw.ElapsedMilliseconds} ms. Compared {v.PedigreeEntries} pedigree entries, {v.PairMemos} pair memos, {v.CatRecords} cat records: {v.Mismatches.Count} mismatch(es).");
    foreach (var m in v.Mismatches.Take(30))
    {
        Console.WriteLine($"  {m.Source} {m.Cat} {m.Other} game {m.Game:R} ours {m.Ours:R}");
    }

    foreach (var issue in kin.Issues)
    {
        Console.WriteLine("  issue: " + issue);
    }

    var analyzer = new CatManager.Breeding.Genetics.RelationshipAnalyzer(kin);
    foreach (var c in snapshot.Cats.Values.Where(c => c.CoefficientOfInbreeding > 0).OrderByDescending(c => c.CoefficientOfInbreeding))
    {
        var (a, b) = kin.ParentsOf(c.Id);
        if (a is not { } pa || b is not { } pb)
        {
            continue;
        }

        var r = analyzer.Analyze(pa, pb);
        var comp = CatManager.Breeding.Genetics.PedigreeCompleteness.Of(kin, c.Id);
        Console.WriteLine($"{c.Id,4} {c.Name,-16} COI {kin.InbreedingOf(c.Id):P2} (game {c.CoefficientOfInbreeding:P2}) paths sum {r.PathSum:P2}; {comp.Confidence}, depth {comp.Depth}, founders {comp.FounderLines}, unknown {comp.UnknownLines}");
        foreach (var ca in r.CommonAncestors)
        {
            Console.WriteLine($"      via {ca.Ancestor}: {ca.Contribution:P2} over {ca.Paths.Count} path(s): " + string.Join(" | ", ca.Paths.Select(p => string.Join("-", p.FromA.Select(x => x.Value)) + " / " + string.Join("-", p.FromB.Select(x => x.Value)))));
        }
    }

    var noEntry = snapshot.Cats.Keys.Count(id => !kin.HasEntry(id));
    Console.WriteLine($"Cats without a pedigree entry: {noEntry}");
    return v.AllMatch ? 0 : 2;
}
