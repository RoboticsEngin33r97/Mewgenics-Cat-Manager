using System.Buffers.Binary;
using System.Globalization;
using CatManager.Core.GameData;

namespace CatManager.GameData;

/// <summary>
/// Reads the adventure's chapters and their boss and miniboss fights from the user's own game files
/// (BREEDING_FORMULAS.md §26, SAVE_FORMAT.md §2):
/// <list type="bullet">
/// <item>data/chapter_id_enum.gon: chapter order, area names, the save flag that shows each area on the map.</item>
/// <item>data/maps/&lt;chapter&gt;.gon: act, chapter, exits (next_map), levels folder, bosses and minibosses.</item>
/// <item>levels/&lt;folder&gt;/boss|miniboss/…/*.lvl: which enemies each fight places (spawn ids, see <see cref="LevelSpawns"/>).</item>
/// <item>data/spawns.gon: spawn id → character and editor category; data/characters/*.gon: the characters themselves.</item>
/// </list>
/// Nothing is written anywhere; problems are collected as issues and the rest is still read.
/// </summary>
public static class AdventureData
{
    /// <summary>Editor categories of data/spawns.gon that are boss-like: 8 minibosses, 9 cat minibosses, 10 bosses, 11 nemesis bosses.</summary>
    public static readonly IReadOnlySet<int> BossCategories = new HashSet<int> { 8, 9, 10, 11 };

    /// <summary>Every enemy category: 2 to 5 common enemies (cats, medium, small, large) and the boss-like ones.</summary>
    public static readonly IReadOnlySet<int> EnemyCategories = new HashSet<int> { 2, 3, 4, 5, 8, 9, 10, 11 };

    /// <summary>A spawn id of data/spawns.gon: the character it places and its editor category.</summary>
    public readonly record struct Spawn(string Character, int Category);

    /// <summary>Everything read: chapters in game order and the enemy characters by id.</summary>
    public sealed record Result(IReadOnlyList<ChapterInfo> Chapters, IReadOnlyDictionary<string, EnemyInfo> Enemies)
    {
        public IReadOnlyList<DifficultyInfo> Difficulties { get; init; } = [];
    }

    /// <summary>
    /// data/difficulties.gon: the levels that have a name in the game's texts (DIFFICULTY_NAME_n). The file goes further, for
    /// play with a quest item, but the player cannot choose those.
    /// </summary>
    public static IReadOnlyList<DifficultyInfo> Difficulties(GonObject root, GameTextTable text)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(text);
        var list = new List<DifficultyInfo>();
        foreach (var (key, value) in root.Entries)
        {
            if (Int(key) is { } level && value is GonObject o && text.Get("DIFFICULTY_NAME_" + key) is { Length: > 1 } name
                && double.TryParse(o.Str("boss_health_multiplier"), NumberStyles.Float, CultureInfo.InvariantCulture, out var health))
            {
                list.Add(new DifficultyInfo(level, name[..1].ToUpperInvariant() + name[1..].ToLowerInvariant(), health, Int(o.Str("boss_elite_buffs")) ?? 0));
            }
        }

        return [.. list.OrderBy(d => d.Level)];
    }

    /// <summary>Reads chapters and enemies from the game package.</summary>
    public static Result Load(GpakArchive gpak, GameTextTable text, ICollection<string> issues)
    {
        ArgumentNullException.ThrowIfNull(gpak);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(issues);
        GonObject? Gon(string name)
        {
            if (!gpak.Contains(name))
            {
                return null;
            }

            try
            {
                return GonParser.Parse(gpak.ReadText(name), lenient: true);
            }
            catch (FormatException ex)
            {
                issues.Add($"{name}: {ex.Message}");
                return null;
            }
        }

        var chapterEnum = Gon("data/chapter_id_enum.gon");
        var spawns = Gon("data/spawns.gon");
        if (chapterEnum is null || spawns is null)
        {
            issues.Add("Adventure chapters not read: data/chapter_id_enum.gon or data/spawns.gon is missing.");
            return new Result([], new Dictionary<string, EnemyInfo>());
        }

        var maps = gpak.EntryNames.Where(n => n.StartsWith("data/maps/", StringComparison.Ordinal) && n.EndsWith(".gon", StringComparison.Ordinal))
            .ToDictionary(n => n["data/maps/".Length..^".gon".Length], n => n, StringComparer.Ordinal);
        var characters = gpak.EntryNames.Where(n => n.StartsWith("data/characters/", StringComparison.Ordinal) && n.EndsWith(".gon", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(Gon).OfType<GonObject>().ToList();
        var levels = gpak.EntryNames.Where(n => n.StartsWith("levels/", StringComparison.Ordinal) && n.EndsWith(".lvl", StringComparison.Ordinal)).ToList();
        var result = Build(chapterEnum, id => maps.TryGetValue(id, out var n) ? Gon(n) : null, spawns, characters, levels, name =>
        {
            try
            {
                return gpak.Read(name);
            }
            catch (InvalidDataException ex)
            {
                issues.Add($"{name}: {ex.Message}");
                return null;
            }
        }, text, issues);
        if (Gon("data/boss_cutscene_info.gon") is { } cutscenes)
        {
            result = WithNames(result, cutscenes, text);
        }

        if (Gon("data/difficulties.gon") is { } difficulties)
        {
            result = result with { Difficulties = Difficulties(difficulties, text) };
        }

        return Gon("data/adventure_progression_unlocks.gon") is { } unlocks ? WithGates(result, Gates(unlocks)) : result;
    }

    /// <summary>
    /// The fights that join their pool only once unlocked: every block of data/adventure_progression_unlocks.gon with
    /// <c>unlock_boss</c>, by the unlocked id. VERIFIED: read as the game data states it (Queen Hippo after completing the
    /// Alley 3 times; Gambit, Rat King, Bumblefoot, Infested Duo after one completion of their chapter; the Jester
    /// miniboss with the Jester class); the wiki's area pages say the same.
    /// </summary>
    public static IReadOnlyDictionary<string, EncounterGate> Gates(GonObject unlocks)
    {
        ArgumentNullException.ThrowIfNull(unlocks);
        var gates = new Dictionary<string, EncounterGate>(StringComparer.Ordinal);
        foreach (var (key, value) in unlocks.Entries)
        {
            if (value is not GonObject o)
            {
                continue;
            }

            var gate = new EncounterGate(key, o.Str("complete_chapter"), Int(o.Str("repeat")) ?? 1);
            foreach (var (k, v) in o.Entries)
            {
                if (k != "unlock_boss")
                {
                    continue;
                }

                IEnumerable<string> ids = v switch
                {
                    GonScalar s => [s.Value],
                    GonList l => l.Items.OfType<GonScalar>().Select(s => s.Value),
                    _ => [],
                };
                foreach (var id in ids.Where(id => id.Length > 0))
                {
                    gates.TryAdd(id, gate);
                }
            }
        }

        return gates;
    }

    /// <summary>
    /// The fights under the names the game gives them (data/boss_cutscene_info.gon <c>name</c>, e.g. infestedduo → Infested
    /// Duo); fights without an entry keep the name of their enemies.
    /// </summary>
    public static Result WithNames(Result result, GonObject cutscenes, GameTextTable text)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(cutscenes);
        ArgumentNullException.ThrowIfNull(text);
        string? NameOf(string id) => cutscenes[id] is GonObject o && text.Get(o.Str("name")) is { Length: > 0 } n ? n : null;
        IReadOnlyList<string> QuotesOf(string id) => cutscenes[id] is GonObject o && o["quotes"] is GonList l
            ? [.. l.Items.OfType<GonScalar>().Select(s => text.Get(s.Value)).OfType<string>().Where(s => s.Length > 0)]
            : [];
        var chapters = result.Chapters
            .Select(c => c with { Encounters = [.. c.Encounters.Select(e => (NameOf(e.Id) is { } n ? e with { Name = n } : e) with { Quotes = QuotesOf(e.Id is "boss" && e.Enemies.Count > 0 ? e.Enemies[0].ToLowerInvariant() : e.Id) })] })
            .ToList();
        return result with { Chapters = chapters };
    }

    /// <summary>The chapters with each gated fight's <see cref="EncounterInfo.Gate"/> set.</summary>
    public static Result WithGates(Result result, IReadOnlyDictionary<string, EncounterGate> gates)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(gates);
        var chapters = result.Chapters
            .Select(c => c with { Encounters = [.. c.Encounters.Select(e => gates.TryGetValue(e.Id, out var g) ? e with { Gate = g } : e)] })
            .ToList();
        return result with { Chapters = chapters };
    }

    /// <summary>Builds the chapters from already read parts (used by <see cref="Load"/> and by tests).</summary>
    /// <param name="map">A chapter id → its data/maps file, or null.</param>
    /// <param name="levels">Every level file name in the package.</param>
    /// <param name="readLevel">A level file name → its bytes, or null.</param>
    public static Result Build(GonObject chapterEnum, Func<string, GonObject?> map, GonObject spawns, IEnumerable<GonObject> characters,
        IReadOnlyCollection<string> levels, Func<string, byte[]?> readLevel, GameTextTable text, ICollection<string> issues)
    {
        ArgumentNullException.ThrowIfNull(chapterEnum);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(spawns);
        ArgumentNullException.ThrowIfNull(characters);
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(readLevel);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(issues);

        var enemies = new Dictionary<string, EnemyInfo>(StringComparer.Ordinal);
        foreach (var root in characters)
        {
            foreach (var (id, value) in root.Entries)
            {
                if (value is GonObject o && !enemies.ContainsKey(id))
                {
                    enemies[id] = Enemy(id, o, text);
                }
            }
        }

        var spawnTable = SpawnTable(spawns);
        var order = chapterEnum["chapter_id_enum"] is GonList l ? l.Items.OfType<GonScalar>().Select(s => s.Value).ToList() : [];
        var names = chapterEnum.Obj("chapter_names");
        var flags = chapterEnum.Obj("pause_menu_completion_hints")?.Obj("map_areas");
        var chapters = new List<ChapterInfo>();
        var arts = new Dictionary<string, string>(StringComparer.Ordinal); // chapter → the exit art other maps show for it
        foreach (var id in order)
        {
            if (flags?.Str(id) is not { } flag || map(id) is not { } m)
            {
                continue; // debug and tutorial have no map flag: not part of a real adventure
            }

            var act = Int(m.Str("act"));
            var chapter = Int(m.Str("chapter"));
            if (act is null || chapter is null)
            {
                issues.Add($"data/maps/{id}.gon: no act or chapter.");
                continue;
            }

            var next = new List<string>();
            foreach (var (_, node) in m.Obj("nodes")?.Entries ?? [])
            {
                if (node is GonObject n && n.Str("type") == "exit" && n.Str("next_map") is { } nm)
                {
                    var to = nm.EndsWith(".gon", StringComparison.Ordinal) ? nm[..^4] : nm;
                    if (n.Str("override_art") is { Length: > 0 } art)
                    {
                        arts.TryAdd(to, art);
                    }

                    if (!next.Contains(to, StringComparer.Ordinal))
                    {
                        next.Add(to);
                    }
                }
            }

            var folder = m.Obj("levels")?.Str("folder") ?? id;
            var encounters = new List<EncounterInfo>();
            encounters.AddRange(Encounters(m.Obj("bosses"), folder, "boss", EncounterKind.Boss));
            if (!encounters.Any(e => e.Kind == EncounterKind.Boss))
            {
                // No bosses block: the chapter's boss levels sit straight in levels/<folder>/boss/.
                var enemiesHere = Placed(levels.Where(n => n.StartsWith($"levels/{folder}/boss/", StringComparison.Ordinal)));
                if (enemiesHere.Count > 0)
                {
                    encounters.Add(new EncounterInfo("boss", FightName(enemiesHere), EncounterKind.Boss, enemiesHere));
                }
            }

            encounters.AddRange(Encounters(m.Obj("minibosses"), folder, "miniboss", EncounterKind.Miniboss));
            chapters.Add(new ChapterInfo(id, text.Get(names?.Str(id)) ?? Humanize(id), act.Value, chapter.Value, flag, next, encounters, m.Str("world_name_frame"))
            {
                Battles = Battles(m.Obj("levels"), folder),
            });
        }

        // Exits only to chapters of the same act that exist. Hidden exits count (the secret last chapter is behind one);
        // the Alley's hidden exits to the Desert and the Lab lead to another act and are left out.
        var actOf = chapters.ToDictionary(c => c.Id, c => c.Act, StringComparer.Ordinal);
        chapters = [.. chapters.Select(c => c with { Next = [.. c.Next.Where(n => actOf.TryGetValue(n, out var a) && a == c.Act)], Art = arts.GetValueOrDefault(c.Id) })];
        return new Result(chapters, enemies);

        List<IReadOnlyList<string>> Battles(GonObject? block, string folder)
        {
            var folders = block?["easy"] switch
            {
                GonList list => list.Items.OfType<GonScalar>().Select(s => s.Value).Distinct(StringComparer.Ordinal).ToList(),
                GonScalar s => [s.Value],
                _ => new List<string>(),
            };
            return [.. folders.SelectMany(f => levels.Where(n => n.StartsWith($"levels/{folder}/{f}/", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                .Select(n => readLevel(n) is { } bytes ? LevelSpawns(bytes, spawnTable, EnemyCategories).Select(s => s.Character).ToList() : [])
                .Where(l => l.Count > 0)];
        }

        IEnumerable<EncounterInfo> Encounters(GonObject? block, string folder, string kind, EncounterKind k)
        {
            foreach (var (key, value) in block?.Entries ?? [])
            {
                var sub = value is GonObject o ? o.Str("subfolder") ?? key : key;
                var placed = Placed(levels.Where(n => n.StartsWith($"levels/{folder}/{kind}/{sub}/", StringComparison.Ordinal)));
                if (placed.Count == 0)
                {
                    issues.Add($"levels/{folder}/{kind}/{sub}: no level places a boss-like enemy.");
                }

                yield return new EncounterInfo(key, placed.Count > 0 ? FightName(placed) : Humanize(key), k, placed);
            }
        }

        // The enemies the levels place, main one first: highest category, then highest health, then most levels.
        List<string> Placed(IEnumerable<string> files)
        {
            var count = new Dictionary<string, (int Levels, int Category)>(StringComparer.Ordinal);
            foreach (var f in files.Order(StringComparer.Ordinal))
            {
                if (readLevel(f) is not { } bytes)
                {
                    continue;
                }

                foreach (var s in LevelSpawns(bytes, spawnTable).Distinct())
                {
                    count[s.Character] = (count.GetValueOrDefault(s.Character).Levels + 1, s.Category);
                }
            }

            return [.. count
                .OrderByDescending(kv => kv.Value.Category == 10 || kv.Value.Category == 11)
                .ThenByDescending(kv => enemies.GetValueOrDefault(kv.Key)?.Health ?? 0)
                .ThenByDescending(kv => kv.Value.Levels)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key)];
        }

        string NameOf(string enemy) => enemies.TryGetValue(enemy, out var e) ? e.Name : Humanize(enemy);

        // The main enemy's name; "A & B" when the second enemy has at least half the main one's health (Chubs & Nubs).
        string FightName(List<string> placed)
        {
            var main = enemies.GetValueOrDefault(placed[0])?.Health ?? 0;
            return placed.Count > 1 && main > 0 && (enemies.GetValueOrDefault(placed[1])?.Health ?? 0) * 2 >= main
                ? NameOf(placed[0]) + " & " + NameOf(placed[1])
                : NameOf(placed[0]);
        }
    }

    /// <summary>data/spawns.gon: spawn id → (object, editor category), for entries that name an object.</summary>
    public static IReadOnlyDictionary<int, Spawn> SpawnTable(GonObject spawns)
    {
        ArgumentNullException.ThrowIfNull(spawns);
        var table = new Dictionary<int, Spawn>();
        foreach (var (key, value) in spawns.Entries)
        {
            if (value is GonObject o && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && o.Str("object") is { Length: > 0 } obj)
            {
                table[id] = new Spawn(obj, Int(o.Obj("editor")?.Str("category")) ?? 0);
            }
        }

        return table;
    }

    /// <summary>
    /// The boss-like spawns (<see cref="BossCategories"/>) a level file places. A .lvl file starts with
    /// <c>u32 version, u32 width, u32 height</c>; its spawns are records of <c>u16 x, u16 y, u32 spawn id</c>. The records are
    /// found by scanning for 8-byte groups whose coordinates are inside the grid and whose id is a boss-like spawn
    /// (TESTED: on every boss and miniboss level of game 1.1 this finds exactly the fight's own enemies, e.g. Big Slime on
    /// the three Caves miniboss levels). With <see cref="EnemyCategories"/> also the common enemies: TESTED against the game's log
    /// for eleven levels, the species it names are the ones found. The scan starts after the header's fourth number, which looks
    /// like a spawn id. Objects are ignored.
    /// </summary>
    public static IEnumerable<Spawn> LevelSpawns(byte[] level, IReadOnlyDictionary<int, Spawn> table, IReadOnlySet<int>? categories = null)
    {
        categories ??= BossCategories;
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(table);
        if (level.Length < 12)
        {
            yield break;
        }

        var width = BinaryPrimitives.ReadInt32LittleEndian(level.AsSpan(4));
        var height = BinaryPrimitives.ReadInt32LittleEndian(level.AsSpan(8));
        if (width is <= 0 or > 1000 || height is <= 0 or > 1000)
        {
            yield break;
        }

        for (var i = 16; i + 8 <= level.Length; i++)
        {
            var x = BinaryPrimitives.ReadUInt16LittleEndian(level.AsSpan(i));
            var y = BinaryPrimitives.ReadUInt16LittleEndian(level.AsSpan(i + 2));
            var id = BinaryPrimitives.ReadInt32LittleEndian(level.AsSpan(i + 4));
            if (x < width && y < height && table.TryGetValue(id, out var s) && categories.Contains(s.Category))
            {
                yield return s;
            }
        }
    }

    private static readonly (string Name, Core.Models.StatKind Kind)[] StatNames =
        [.. Enum.GetValues<Core.Models.StatKind>().Select(k => (k.ToString().ToLowerInvariant(), k))];

    private static readonly string[] ExtraTurnKeys = ["dispersed_bonus_turns", "evenly_dispersed_bonus_turns", "round_start_bonus_turns", "round_end_bonus_turns"];

    private static EnemyInfo Enemy(string id, GonObject o, GameTextTable text)
    {
        var props = o.Obj("properties");
        var passives = new List<KeyValuePair<string, string?>>();
        foreach (var (k, v) in o.Obj("passives")?.Entries ?? [])
        {
            passives.Add(new(k, v is GonScalar s ? s.Value : null));
        }

        var abilities = new List<string>();
        foreach (var (_, v) in o.Obj("abilities")?.Entries ?? [])
        {
            switch (v)
            {
                case GonScalar s when s.Value is { Length: > 0 } and not "None":
                    abilities.Add(s.Value);
                    break;
                case GonList list:
                    abilities.AddRange(list.Items.OfType<GonScalar>().Select(x => x.Value).Where(x => x is { Length: > 0 } and not "None"));
                    break;
            }
        }

        var size = props?.Str("size");
        return new EnemyInfo(id, text.Get(o.Obj("graphics")?.Str("name")) ?? Humanize(id), Int(props?.Str("health")), props?.Str("tag"),
            size is { Length: > 0 } && size != "1x1", passives, abilities)
        {
            Stats = StatNames.Select(s => (s.Kind, Value: Int(o.Obj("stats")?.Str(s.Name)))).Where(s => s.Value is not null).ToDictionary(s => s.Kind, s => s.Value!.Value),
            ExtraTurns = ExtraTurnKeys.Sum(k => Int(props?.Str(k)) ?? 0),
            Description = text.Get(o.Obj("graphics")?.Str("tooltip") ?? o.Str("tooltip")) is { Length: > 0 } desc ? desc : null,
        };
    }

    private static int? Int(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>"QueenHippo" → "Queen Hippo", "cavecatfamily" → "Cavecatfamily".</summary>
    private static string Humanize(string id)
    {
        var sb = new System.Text.StringBuilder(id.Length + 4);
        for (var i = 0; i < id.Length; i++)
        {
            var c = id[i];
            if (c == '_')
            {
                sb.Append(' ');
                continue;
            }

            if (i > 0 && char.IsUpper(c) && char.IsLower(id[i - 1]))
            {
                sb.Append(' ');
            }

            sb.Append(i == 0 ? char.ToUpperInvariant(c) : c);
        }

        return sb.ToString();
    }
}
