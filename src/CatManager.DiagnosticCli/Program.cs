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
        catmanager-diag kinship <save.sav>
        catmanager-diag catart  <save.sav>
        catmanager-diag breed   <save.sav> <cat id A> <cat id B> <stimulation> [samples]
        catmanager-diag breedcheck <save.sav>
        catmanager-diag rooms <save.sav>
        catmanager-diag stimcheck <save or folder> [more saves…]   (tests the Stimulation rules over a series of saves)
        catmanager-diag swf <entry> [filter]   (symbols, frame counts and frame labels of a SWF in the gpak)
        catmanager-diag gpak <name filter> [output folder]   (lists, or copies matching entries for local study)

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
        case "breed" when args.Length >= 5:
            return await BreedReport(args[1], args[2], args[3], args[4], args.Length >= 6 ? args[5] : null);
        case "breedcheck" when args.Length >= 2:
            return await BreedCheck(args[1]);
        case "catart" when args.Length >= 2:
            return await CatArtReport(args[1]);
        case "gpak" when args.Length >= 2:
            return GpakDump(args[1], args.Length >= 3 ? args[2] : null);
        case "swf" when args.Length >= 2:
            return SwfReport(args[1], args.Length >= 3 ? args[2] : null);
        case "rooms" when args.Length >= 2:
            return await RoomsReport(args[1]);
        case "stimcheck" when args.Length >= 2:
            return await StimCheck(args[1..]);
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

    Console.WriteLine($"Adventure: {(s.Adventure is null ? "none" : $"{s.Adventure.TeamName ?? "(no name)"}: {string.Join(", ", s.Adventure.Members)}")}");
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
    Console.WriteLine($"Furniture {catalog.FurnitureCount}, birth_defects pool [{string.Join(", ", catalog.DisorderPool("birth_defects") ?? [])}]");
    Console.WriteLine($"object_cattree1 -> {catalog.Furniture("object_cattree1")}");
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

static CatManager.Core.GameData.IGameCatalog LoadCatalog()
{
    var path = SaveLocator.Discover().GamePackagePath;
    return path is null
        ? new CatManager.Core.GameData.EmptyGameCatalog("resources.gpak not found")
        : CatManager.GameData.GameCatalog.Load(CatManager.GameData.GpakArchive.Open(path));
}

static async Task<int> BreedReport(string savePath, string idA, string idB, string stim, string? samplesText)
{
    var snapshot = await new CatManager.SaveParser.SaveFileReader().ReadAsync(savePath);
    var catalog = LoadCatalog();
    var kin = new CatManager.Breeding.Genetics.KinshipCalculator(snapshot.Pedigree);
    var ca = snapshot.Cats[new CatId(long.Parse(idA, CultureInfo.InvariantCulture))];
    var cb = snapshot.Cats[new CatId(long.Parse(idB, CultureInfo.InvariantCulture))];
    var a = CatManager.Breeding.Inheritance.ParentGenetics.From(ca, catalog);
    var b = CatManager.Breeding.Inheritance.ParentGenetics.From(cb, catalog);
    var cond = new CatManager.Breeding.Inheritance.BreedingConditions(int.Parse(stim, CultureInfo.InvariantCulture), kin.Kinship(ca.Id, cb.Id),
        CatManager.Breeding.Inheritance.ParentGenetics.InbreedingDisorderPool(catalog));
    var p = CatManager.Breeding.Inheritance.InheritanceCalculator.Predict(a, b, cond);
    string P(double v) => (v * 100).ToString("0.00", CultureInfo.InvariantCulture) + "%";
    Console.WriteLine($"A {a.Name} ({a.Sex})  B {b.Name} ({b.Sex})  Stimulation {cond.Stimulation}  kitten COI {P(cond.Inbreeding)}");
    foreach (var s in p.Stats)
    {
        Console.WriteLine($"  {s.Stat,-13} A {s.FromA} ({P(s.ChanceFromA)})  B {s.FromB} ({P(s.ChanceFromB)})  expected {s.Expected:0.00}");
    }

    Console.WriteLine($"  Total base stats expected {p.ExpectedTotal:0.00}");
    Console.WriteLine($"Actives (any {P(p.AnyActiveChance)}):  A [{string.Join(", ", a.Actives.Select(x => $"{x.Id}{(x.IsCollarless ? "*" : "")}/{catalog.Ability(x.Id)?.Class}"))}]  B [{string.Join(", ", b.Actives.Select(x => $"{x.Id}{(x.IsCollarless ? "*" : "")}/{catalog.Ability(x.Id)?.Class}"))}]");
    foreach (var t in p.Actives)
    {
        Console.WriteLine($"  {t.Name,-24} {P(t.Chance)} {t.Origin} {t.Note}");
    }

    Console.WriteLine($"Passives (any {P(p.AnyPassiveChance)}):");
    foreach (var t in p.Passives)
    {
        Console.WriteLine($"  {t.Name,-24} {P(t.Chance)} {t.Origin} {t.Note}  class={catalog.Passive(t.Id)?.Class}");
    }

    Console.WriteLine($"Disorders (any {P(p.AnyDisorderChance)}, inbreeding {P(p.InbreedingDisorderChance)}):");
    foreach (var t in p.Disorders)
    {
        Console.WriteLine($"  {t.Name,-24} {P(t.Chance)} {t.Origin}");
    }

    Console.WriteLine($"Parts (new birth defect {P(p.NewBirthDefectChance)}):");
    foreach (var part in p.Parts)
    {
        Console.WriteLine($"  {part.Group,-10} {string.Join(" | ", part.Outcomes.Select(o => $"{o.Label} [{o.Kind}] {P(o.Chance)}"))}{(part.Uncertain ? " (uncertain)" : "")}");
    }

    if (p.TwinChance is { } tw)
    {
        Console.WriteLine($"Twins {P(tw)}");
    }

    foreach (var n in p.Notes)
    {
        Console.WriteLine("Note: " + n);
    }

    if (samplesText is not null)
    {
        var n = long.Parse(samplesText, CultureInfo.InvariantCulture);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var sim = CatManager.Breeding.Inheritance.KittenSimulator.Run(a, b, cond, n, 12345);
        Console.WriteLine($"Monte Carlo {sim.Samples} kittens in {sw.ElapsedMilliseconds} ms");
        double worst = 0;
        string worstWhat = "";
        void Cmp(string what, double expected, double observed)
        {
            var d = Math.Abs(expected - observed);
            if (d > worst)
            {
                worst = d;
                worstWhat = $"{what}: analytic {P(expected)} simulated {P(observed)}";
            }
        }

        Cmp("any active", p.AnyActiveChance, sim.AnyActive);
        Cmp("any passive", p.AnyPassiveChance, sim.AnyPassive);
        Cmp("any disorder", p.AnyDisorderChance, sim.AnyDisorder);
        Cmp("inbreeding disorder", p.InbreedingDisorderChance, sim.InbreedingDisorder);
        foreach (var t in p.Actives) Cmp("active " + t.Id, t.Chance, sim.Actives.GetValueOrDefault(t.Id));
        foreach (var t in p.Passives) Cmp("passive " + t.Id, t.Chance, sim.Passives.GetValueOrDefault(t.Id));
        foreach (var t in p.Disorders) Cmp("disorder " + t.Id, t.Chance, sim.Disorders.GetValueOrDefault(t.Id));
        foreach (var kv in p.TotalBaseStats) Cmp("total " + kv.Key, kv.Value, sim.TotalBaseStats.GetValueOrDefault(kv.Key));
        foreach (var part in p.Parts)
        {
            foreach (var o in part.Outcomes) Cmp($"{part.Group} {o.Label}", o.Chance, sim.Parts[part.Group].GetValueOrDefault(o.Key));
        }

        Console.WriteLine($"Largest difference: {worstWhat}");
    }

    return 0;
}

// Checks the rules against the kittens already in the save: every base stat must equal one parent's value,
// every inherited active must be one of a parent's actives, and every part should be a parent's version.
static async Task<int> BreedCheck(string savePath)
{
    var snapshot = await new CatManager.SaveParser.SaveFileReader().ReadAsync(savePath);
    var catalog = LoadCatalog();
    int kittens = 0, statsOk = 0, statsTotal = 0, partsFromParents = 0, partsTotal = 0, activesOk = 0, activesTotal = 0;
    var statMisses = new List<string>();
    var partMisses = new List<string>();
    static string Describe(CatManager.Breeding.Inheritance.PartVersion p) => $"{p.Index}:{p.Kind}";
    foreach (var c in snapshot.Cats.Values.OrderBy(c => c.Id.Value))
    {
        if (!snapshot.Pedigree!.Entries.TryGetValue(c.Id, out var e) || e.ParentA is not { } ia || e.ParentB is not { } ib
            || !snapshot.Cats.TryGetValue(ia, out var pa) || !snapshot.Cats.TryGetValue(ib, out var pb))
        {
            continue;
        }

        kittens++;
        foreach (var k in Enum.GetValues<StatKind>())
        {
            statsTotal++;
            var v = c.Stats.Heritable[k];
            if (v == pa.Stats.Heritable[k] || v == pb.Stats.Heritable[k])
            {
                statsOk++;
            }
            else
            {
                statMisses.Add($"{c.Name}#{c.Id.Value} {k} {v} (parents {pa.Stats.Heritable[k]}/{pb.Stats.Heritable[k]})");
            }
        }

        var gk = CatManager.Breeding.Inheritance.ParentGenetics.From(c, catalog);
        var ga = CatManager.Breeding.Inheritance.ParentGenetics.From(pa, catalog);
        var gb = CatManager.Breeding.Inheritance.ParentGenetics.From(pb, catalog);
        foreach (var key in CatManager.Breeding.Inheritance.ParentGenetics.AllParts)
        {
            partsTotal++;
            if (gk.Parts[key].SameAs(ga.Parts[key]) || gk.Parts[key].SameAs(gb.Parts[key]))
            {
                partsFromParents++;
            }
            else
            {
                partMisses.Add($"{c.Name}#{c.Id.Value} {key}: {Describe(gk.Parts[key])} (parents {Describe(ga.Parts[key])} / {Describe(gb.Parts[key])})");
            }
        }

        foreach (var id in c.Abilities.Inherited.Where(x => !CatAbilities.IsEmpty(x)))
        {
            activesTotal++;
            if (pa.Abilities.Accessible.Contains(id) || pb.Abilities.Accessible.Contains(id))
            {
                activesOk++;
            }
            else
            {
                Console.WriteLine($"  {c.Name}: inherited {id} [{catalog.Ability(id)?.Class}] collar {c.Collar}; acc [{string.Join(",", c.Abilities.Accessible)}]; A {pa.Collar} [{string.Join(",", pa.Abilities.Accessible)}] inh [{string.Join(",", pa.Abilities.Inherited)}]; B {pb.Collar} [{string.Join(",", pb.Abilities.Accessible)}] inh [{string.Join(",", pb.Abilities.Inherited)}]");
            }
        }
    }

    Console.WriteLine($"Kittens with both parents on record: {kittens}");
    Console.WriteLine($"Base stats equal to a parent's: {statsOk}/{statsTotal}");
    foreach (var m in statMisses.Take(20))
    {
        Console.WriteLine("  " + m);
    }

    Console.WriteLine($"Parts equal to a parent's part on the same side: {partsFromParents}/{partsTotal}");
    foreach (var m in partMisses)
    {
        Console.WriteLine("  " + m);
    }

    Console.WriteLine($"'Inherited' actives found among a parent's current actives: {activesOk}/{activesTotal}");
    return 0;
}

static int SwfReport(string entry, string? filter)
{
    var path = SaveLocator.Discover().GamePackagePath;
    if (path is null)
    {
        Console.Error.WriteLine("resources.gpak not found.");
        return 2;
    }

    var gpak = CatManager.GameData.GpakArchive.Open(path);
    var swf = CatManager.GameData.Swf.SwfDocument.Load(gpak.Read(entry));
    foreach (var (name, id) in swf.Symbols.OrderBy(s => s.Key, StringComparer.Ordinal))
    {
        if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        if (swf.KindOf(id) != CatManager.GameData.Swf.SwfCharacterKind.Sprite)
        {
            Console.WriteLine($"{name} #{id} {swf.KindOf(id)}");
            continue;
        }

        var labels = swf.FrameLabels(id);
        var tags = string.Join(" ", swf.SpriteTagCounts(id).OrderBy(t => t.Key).Select(t => $"{t.Key}:{t.Value}"));
        Console.WriteLine($"{name} #{id} frames {swf.FrameCount(id)} tags [{tags}]" + (labels.Count > 0 ? " labels " + string.Join(", ", labels.Select(l => $"{l.Frame}={l.Label}")) : ""));
    }

    return 0;
}

static int GpakDump(string filter, string? outDir)
{
    var path = SaveLocator.Discover().GamePackagePath;
    if (path is null)
    {
        Console.Error.WriteLine("resources.gpak not found.");
        return 1;
    }

    var gpak = CatManager.GameData.GpakArchive.Open(path);
    var refused = 0;
    foreach (var name in gpak.EntryNames.Where(n => n.Contains(filter, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
    {
        var exportable = CatManager.GameData.GameMediaPolicy.MayExport(name);
        if (outDir is null || !exportable)
        {
            Console.WriteLine(outDir is not null ? name + "  (not written: game media stays in memory)" : name);
            continue;
        }

        // Entry names come from the archive: never let one write outside the output folder.
        if (CatManager.GameData.ArchivePaths.ResolveInside(outDir, name) is not { } target)
        {
            Console.Error.WriteLine($"{name}  (not written: the name would leave the output folder or is not a valid file name)");
            refused++;
            continue;
        }

        Console.WriteLine(name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, gpak.Read(name));
    }

    return refused == 0 ? 0 : 2;
}

static async Task<int> RoomsReport(string savePath)
{
    var snapshot = await new CatManager.SaveParser.SaveFileReader().ReadAsync(savePath);
    var house = CatManager.Breeding.Rooms.RoomCalculator.Compute(snapshot, LoadCatalog());
    Console.WriteLine($"Day {snapshot.CurrentDay}: house Appeal {house.HouseAppeal}, {house.StoredFurniture} pieces in storage");
    foreach (var r in house.Rooms)
    {
        Console.WriteLine($"{r.DisplayName} ({r.Room}): Stimulation {r.Stimulation}, Comfort {r.Comfort} (crowding {r.CrowdingComfort}), Health {r.Health}, Evolution {r.Evolution}, {r.Cats.Count} cats{(r.BreedingSuppressed ? ", breeding suppressed" : "")}");
        foreach (var f in r.Furniture)
        {
            Console.WriteLine($"    {f.Name,-28} {string.Join(" ", f.Info?.Effects.Select(e => $"{e.Key} {e.Value:+0;-0}") ?? ["(unknown furniture)"])}");
        }

        foreach (var u in r.UnrecognisedFlags)
        {
            Console.WriteLine($"    unrecognised flags: {u}");
        }
    }

    return 0;
}

static async Task<int> StimCheck(string[] paths)
{
    var files = paths.SelectMany(p => Directory.Exists(p)
        ? Directory.EnumerateFiles(p).Where(f => f.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".savbackup", StringComparison.OrdinalIgnoreCase))
        : [p]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    var reader = new CatManager.SaveParser.SaveFileReader();
    var saves = new List<SaveSnapshot>();
    foreach (var f in files)
    {
        var s = await reader.ReadAsync(f);
        Console.WriteLine($"  {Path.GetFileName(f)}: day {s.CurrentDay}, {s.Cats.Count} cats, {s.Furniture.Count} furniture");
        saves.Add(s);
    }

    var report = CatManager.Breeding.Rooms.StimulationEvidence.Analyse(saves, LoadCatalog());
    Console.WriteLine($"Kittens placed in a room: {report.Kittens.Count}");
    foreach (var k in report.Kittens)
    {
        Console.WriteLine($"  {k.Name}: day {k.DayBefore}->{k.DayAfter} {k.Room} S={k.Stimulation}{(k.RoomComplete ? "" : " (incomplete)")} higher stat {k.HigherStatTaken.Count(x => x)}/{k.HigherStatTaken.Count}, mutation {k.MutationTaken.Count(x => x)}/{k.MutationTaken.Count}");
    }

    foreach (var s in report.Skipped)
    {
        Console.WriteLine("  skipped: " + s);
    }

    foreach (var c in new[] { report.Stats, report.Mutations })
    {
        Console.WriteLine($"{c.Rule}: {c.Observed}/{c.Trials} observed, rule expects {c.ExpectedByRule:0.0} ± {c.StandardDeviation:0.0} (z {c.Z:+0.00;-0.00}), 50/50 expects {c.ExpectedAt50:0.0}, ln LR {c.LogLikelihoodRatio:+0.00;-0.00}");
    }

    return 0;
}
