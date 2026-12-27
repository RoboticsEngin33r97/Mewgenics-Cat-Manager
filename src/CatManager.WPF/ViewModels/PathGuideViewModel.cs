using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Analytics;
using CatManager.Core.Colony;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>One area on the Path Guide map: where it is drawn, its game art and its state.</summary>
public sealed partial class MapNodeVm : ObservableObject
{
    public MapNodeVm(ChapterInfo chapter, double x, double y, bool unlocked, string bosses)
    {
        Chapter = chapter;
        X = x;
        Y = y;
        IsUnlocked = unlocked;
        Art = new IconRef(GameIconKind.MapArt, chapter.Art is { } a ? "area:" + a : "node:MapNode_Home", Title: chapter.Name);
        TitleArt = chapter.TitleFrame is { } t ? new IconRef(GameIconKind.MapArt, "title:" + t, Title: chapter.Name) : null;
        Tooltip = unlocked
            ? $"{chapter.Name} (act {chapter.Act}, chapter {chapter.Chapter}). {bosses} Click to plan a route here."
            : $"{chapter.Name} (act {chapter.Act}, chapter {chapter.Chapter}): not unlocked in your save yet. {bosses}";
    }

    public ChapterInfo Chapter { get; }
    public string Id => Chapter.Id;
    public string Name => Chapter.Name;

    /// <summary>Top left of the node on the map canvas.</summary>
    public double X { get; }

    public double Y { get; }

    public bool IsUnlocked { get; }

    public IconRef Art { get; }

    public IconRef? TitleArt { get; }

    /// <summary>The game's lock symbol, drawn over a locked area.</summary>
    public static IconRef LockArt { get; } = new(GameIconKind.MapArt, "node:MapNode_Locked");

    /// <summary>The game's boss marker, drawn on an area on the route.</summary>
    public static IconRef BossArt { get; } = new(GameIconKind.MapArt, "node:MapNode_Boss");

    public string Tooltip { get; }

    /// <summary>The area is on the chosen route.</summary>
    [ObservableProperty] public partial bool OnRoute { get; set; }

    /// <summary>The route ends here.</summary>
    [ObservableProperty] public partial bool IsEnd { get; set; }
}

/// <summary>A path between two areas on the map.</summary>
public sealed partial class MapEdgeVm(string from, string to, double x1, double y1, double x2, double y2, bool unlocked) : ObservableObject
{
    public string From { get; } = from;
    public string To { get; } = to;
    public double X1 { get; } = x1;
    public double Y1 { get; } = y1;
    public double X2 { get; } = x2;
    public double Y2 { get; } = y2;
    public bool IsUnlocked { get; } = unlocked;

    [ObservableProperty] public partial bool OnRoute { get; set; }
}

/// <summary>One act of the map.</summary>
public sealed partial class MapActVm(int act, string title, bool unlocked, double width, double height,
    IReadOnlyList<MapNodeVm> nodes, IReadOnlyList<MapEdgeVm> edges) : ObservableObject
{
    public int Act { get; } = act;
    public string Title { get; } = title;

    /// <summary>The act's first area is unlocked.</summary>
    public bool IsUnlocked { get; } = unlocked;

    public double Width { get; } = width;
    public double Height { get; } = height;
    public IReadOnlyList<MapNodeVm> Nodes { get; } = nodes;
    public IReadOnlyList<MapEdgeVm> Edges { get; } = edges;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A fight the route may bring.</summary>
public sealed partial class RouteFightRow(string chapter, string name, string kind, string chance, string details, IReadOnlyList<string> portraits) : ObservableObject
{
    public string Chapter { get; } = chapter;

    public string Name { get; } = name;

    public string Kind { get; } = kind;

    public string Chance { get; } = chance;

    public string Details { get; } = details;

    public IReadOnlyList<string> Portraits { get; } = portraits;

    /// <summary>Its details are open.</summary>
    [ObservableProperty] public partial bool IsOpen { get; set; }

    public bool IsBoss => Kind == "Boss";

    /// <summary>False while the save has not unlocked the fight (it cannot be met yet).</summary>
    public bool Available { get; init; } = true;

    /// <summary>How the fight joins the pool (or how it is picked), one sentence.</summary>
    public string Pool { get; init; } = "";

    /// <summary>A line the boss says before the fight (the game's cutscene text), in quotes; null when none.</summary>
    public string? Quote { get; init; }

    /// <summary>What the wiki says works against it and what to watch out for (DOCUMENTED); null when there is no note.</summary>
    public EnemyNote? Note { get; init; }

    /// <summary>What helps in this fight and who in the team has it; empty when the fight cannot be met or there is no team.</summary>
    public IReadOnlyList<PairReason> Answers { get; init; } = [];

    /// <summary>"Team has 3 of 4 answers", or empty.</summary>
    public string Prepared { get; init; } = "";

    /// <summary>How well the team is prepared: <see cref="ReasonKind.Good"/> from three quarters, <see cref="ReasonKind.Bad"/> below half.</summary>
    public ReasonKind PreparedKind { get; init; }

    public bool HasAnswers => Answers.Count > 0;

    /// <summary>Its enemies, main one first, for the detail card.</summary>
    public IReadOnlyList<EnemyDetailRow> Enemies { get; init; } = [];
}

/// <summary>One enemy of a fight as the game data describes it.</summary>
/// <param name="Facts">Health, size and the like, one line.</param>
public sealed record EnemyDetailRow(string Name, string Portrait, string Facts, IReadOnlyList<DetailLine> Passives, IReadOnlyList<DetailLine> Abilities,
    IReadOnlyList<DetailLine> Statuses)
{
    public bool HasPassives => Passives.Count > 0;

    public bool HasStatuses => Statuses.Count > 0;

    /// <summary>The game's own description of the enemy (its tooltip); null when it has none.</summary>
    public string? Description { get; init; }

    /// <summary>What its passives make it weak to (game data).</summary>
    public IReadOnlyList<string> DataWeak { get; init; } = [];

    /// <summary>What its passives protect it from (game data).</summary>
    public IReadOnlyList<string> DataResists { get; init; } = [];

    public bool HasDataTraits => DataWeak.Count + DataResists.Count > 0;
}

/// <summary>A titled line of the detail card, with the game's icon when it has one (else <see cref="Glyph"/>, a plain symbol).</summary>
public sealed record DetailLine(string Title, string Text)
{
    public IconRef? Icon { get; init; }

    public string Glyph { get; init; } = "";
}

/// <summary>Cats outside the team for one class.</summary>
public sealed record RouteRoleRow(string ClassId, string ClassName, string Need, bool InTeam, IReadOnlyList<RouteCatRow> Cats)
{
    public bool HasCats => Cats.Count > 0;
}

public sealed record RouteCatRow(CatId Id, string Name, string Score, string Why)
{
    public Sex? Sex { get; init; }
}

/// <summary>
/// Team Builder's Path Guide tab: the adventure map from the game data, with the areas the save has unlocked; the user
/// clicks a route on it and gets the four cats (and classes) for it, then the other classes and cats that suit it.
/// Inputs (classes, team size, breeders) come from the Team Builder (BREEDING_FORMULAS.md §26).
/// </summary>
public sealed partial class PathGuideViewModel(SettingsService settings) : ObservableObject
{
    // Map layout: one column per chapter, branches above and below the middle line.
    private const double NodeWidth = 150;
    private const double NodeHeight = 140;
    private const double ColumnGap = 210;
    private const double RowGap = 160;
    private const double Margin = 24;

    private ColonyModel? _colony;
    private RouteMap _map = RouteMap.Empty;
    private Func<TeamOptions>? _options;

    public ObservableCollection<MapActVm> Acts { get; } = [];

    [ObservableProperty] public partial MapActVm? SelectedAct { get; set; }

    partial void OnSelectedActChanged(MapActVm? oldValue, MapActVm? newValue)
    {
        oldValue?.IsSelected = false;
        newValue?.IsSelected = true;
    }

    /// <summary>The chosen route, chapter ids in order.</summary>
    public IReadOnlyList<string> Route { get; private set; } = [];

    [ObservableProperty] public partial string RouteTitle { get; private set; } = "";

    [ObservableProperty] public partial string Status { get; private set; } = "";

    [ObservableProperty] public partial bool HasRoute { get; private set; }

    [ObservableProperty] public partial string TeamSummary { get; private set; } = "";

    [ObservableProperty] public partial string ThreatSummary { get; private set; } = "";

    public ObservableCollection<RouteFightRow> Fights { get; } = [];

    /// <summary>The fight whose details are open (clicked in the list); null when none.</summary>
    [ObservableProperty] public partial RouteFightRow? SelectedFight { get; set; }

    partial void OnSelectedFightChanged(RouteFightRow? oldValue, RouteFightRow? newValue)
    {
        oldValue?.IsOpen = false;
        newValue?.IsOpen = true;
    }

    /// <summary>Opens a fight's details, or closes them when it is already open.</summary>
    [RelayCommand]
    private void SelectFight(RouteFightRow? fight) => SelectedFight = fight is not null && ReferenceEquals(fight, SelectedFight) ? null : fight;

    [RelayCommand]
    private void CloseFight() => SelectedFight = null;

    public ObservableCollection<PairReason> Threats { get; } = [];

    public ObservableCollection<TeamMemberRow> Team { get; } = [];

    /// <summary>What to know before sending the team (<see cref="PathGuide.Warnings"/>).</summary>
    public ObservableCollection<PairReason> Warnings { get; } = [];

    public ObservableCollection<RouteRoleRow> Others { get; } = [];

    /// <summary>The simulated chance to finish the route (<see cref="ExpeditionForecast"/>), always a range and an estimate; empty when there is none.</summary>
    [ObservableProperty] public partial string ForecastHeadline { get; private set; } = "";

    [ObservableProperty] public partial bool HasForecast { get; private set; }

    public static string ForecastDisclaimer => ForecastText.Disclaimer;

    public ObservableCollection<PairReason> ForecastLines { get; } = [];

    /// <summary>Counts the questions, so that an answer to an older one is dropped.</summary>
    private int _forecastNumber;

    /// <summary>Simulates the route in the background; a newer question replaces an older one.</summary>
    private async Task ForecastAsync(PathGuideResult result, ColonyModel colony, DifficultyInfo? difficulty)
    {
        if (result.Team is not { } team)
        {
            return;
        }

        var route = Route.Select(_map.Find).OfType<ChapterInfo>().ToList();
        var number = _forecastNumber;
        HasForecast = true;
        ForecastHeadline = "Simulating the route…";
        var forecast = await Task.Run(() => ExpeditionForecast.Of([.. team.Members.Select(m => SimCat.Of(m.Cat, m.Class, colony.Catalog))],
            result.Profile.Encounters, route, colony.Catalog, difficulty));
        if (number != _forecastNumber)
        {
            return;
        }

        HasForecast = forecast is not null;
        ForecastHeadline = forecast is null ? "" : ForecastText.Headline(forecast);
        foreach (var line in forecast is null ? [] : ForecastText.Lines(forecast))
        {
            ForecastLines.Add(line);
        }
    }

    /// <summary>A new save or new Team Builder settings: rebuild the map and the suggestion.</summary>
    public void Update(ColonyModel? colony, Func<TeamOptions> options, bool compute = true)
    {
        _colony = colony;
        _options = options;
        _map = colony is null ? RouteMap.Empty : RouteMap.Read(colony.Catalog, colony.Snapshot);
        BuildMap();
        var saved = settings.Current.PathGuideRoute;
        var route = saved is { Count: > 0 } && saved.All(_map.IsUnlocked) && saved[^1] is var end && _map.RouteTo(end, saved) is { } r && r.SequenceEqual(saved)
            ? saved
            : _map.DefaultRoute();
        SetRoute(route, remember: false, compute);
    }

    /// <summary>Recomputes the suggestion for the current route (the Team Builder's settings changed).</summary>
    public void Refresh() => Compute();

    [RelayCommand]
    private void SelectAct(MapActVm? act)
    {
        if (act is not null)
        {
            SelectedAct = act;
        }
    }

    /// <summary>A click on an area: the route to it (keeping the branch already chosen where it can).</summary>
    [RelayCommand]
    private void SelectNode(MapNodeVm? node)
    {
        if (node is null)
        {
            return;
        }

        if (!node.IsUnlocked)
        {
            Status = $"{node.Name} is not unlocked in your save yet: only areas you have reached can be planned.";
            return;
        }

        if (_map.RouteTo(node.Id, Route) is { } route)
        {
            SetRoute(route, remember: true);
        }
        else
        {
            Status = $"{node.Name} cannot be reached through areas you have unlocked.";
        }
    }

    private void SetRoute(IReadOnlyList<string> route, bool remember, bool compute = true)
    {
        Route = route;
        if (remember)
        {
            settings.Update(s => s with { PathGuideRoute = [.. route] });
        }

        foreach (var act in Acts)
        {
            foreach (var n in act.Nodes)
            {
                n.OnRoute = route.Contains(n.Id);
                n.IsEnd = route.Count > 0 && route[^1] == n.Id;
            }

            foreach (var e in act.Edges)
            {
                var i = IndexOf(route, e.From);
                e.OnRoute = i >= 0 && i + 1 < route.Count && route[i + 1] == e.To;
            }
        }

        if (route.Count > 0 && _map.Find(route[0]) is { } first)
        {
            SelectedAct = Acts.FirstOrDefault(a => a.Act == first.Act) ?? SelectedAct;
        }

        if (compute)
        {
            Compute();
        }
    }

    private static int IndexOf(IReadOnlyList<string> list, string id)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Lays out each act: chapter 1 on the left, its exits branching up and down, the last chapter back in the middle.</summary>
    private void BuildMap()
    {
        Acts.Clear();
        foreach (var act in _map.Acts)
        {
            if (_map.Start(act) is not { } start)
            {
                continue;
            }

            var chapters = _map.InAct(act).ToList();
            var row = new Dictionary<string, double>(StringComparer.Ordinal) { [start.Id] = 0.5 };
            var branches = start.Next.ToList();
            for (var i = 0; i < branches.Count; i++)
            {
                Follow(branches[i], branches.Count == 1 ? 0.5 : (double)i / (branches.Count - 1));
            }

            foreach (var c in chapters.Where(c => !row.ContainsKey(c.Id)))
            {
                var parents = _map.Before(c.Id).Where(p => row.ContainsKey(p.Id)).ToList();
                row[c.Id] = parents.Count > 0 ? parents.Average(p => row[p.Id]) : 0.5;
            }

            // A chapter reached from more than one branch (the act's last one) sits between them.
            foreach (var c in chapters.Where(c => _map.Before(c.Id).Count() > 1))
            {
                row[c.Id] = _map.Before(c.Id).Where(p => row.ContainsKey(p.Id)).Select(p => row[p.Id]).DefaultIfEmpty(0.5).Average();
            }

            var maxChapter = chapters.Max(c => c.Chapter);
            var pos = chapters.ToDictionary(c => c.Id, c => (X: Margin + ((c.Chapter - 1) * ColumnGap), Y: Margin + (row[c.Id] * RowGap)), StringComparer.Ordinal);
            var nodes = chapters.Select(c => new MapNodeVm(c, pos[c.Id].X, pos[c.Id].Y, _map.IsUnlocked(c.Id), BossLine(c))).ToList();
            var edges = new List<MapEdgeVm>();
            foreach (var c in chapters)
            {
                foreach (var n in c.Next.Where(pos.ContainsKey))
                {
                    var (x1, y1) = pos[c.Id];
                    var (x2, y2) = pos[n];
                    edges.Add(new MapEdgeVm(c.Id, n, x1 + (NodeWidth / 2), y1 + 48, x2 + (NodeWidth / 2), y2 + 48, _map.IsUnlocked(c.Id) && _map.IsUnlocked(n)));
                }
            }

            Acts.Add(new MapActVm(act, Inv($"Act {act}"), _map.IsUnlocked(start.Id), (2 * Margin) + ((maxChapter - 1) * ColumnGap) + NodeWidth,
                (2 * Margin) + RowGap + NodeHeight, nodes, edges));

            void Follow(string id, double r)
            {
                if (row.ContainsKey(id) || _map.Before(id).Count() > 1)
                {
                    return;
                }

                row[id] = r;
                foreach (var n in _map.Find(id)?.Next ?? [])
                {
                    Follow(n, r);
                }
            }
        }

        SelectedAct = Acts.LastOrDefault(a => a.IsUnlocked) ?? Acts.FirstOrDefault();
    }

    private static string BossLine(ChapterInfo c)
    {
        var bosses = c.Bosses.Select(b => b.Name).ToList();
        var minis = c.Minibosses.Select(b => b.Name).ToList();
        var text = bosses.Count switch
        {
            0 => "",
            1 => $"Boss: {bosses[0]}.",
            _ => $"Boss: one of {string.Join(", ", bosses)}.",
        };
        return minis.Count == 0 ? text : text + $" Minibosses: {string.Join(", ", minis)}.";
    }

    private void Compute()
    {
        var wasOpen = SelectedFight;
        SelectedFight = null;
        Fights.Clear();
        Threats.Clear();
        Team.Clear();
        Warnings.Clear();
        Others.Clear();
        _forecastNumber++;
        ForecastLines.Clear();
        ForecastHeadline = "";
        HasForecast = false;
        HasRoute = Route.Count > 0;
        if (_colony is not { } colony || _options is null)
        {
            RouteTitle = "";
            Status = "Open a save to plan a route.";
            TeamSummary = "";
            ThreatSummary = "";
            return;
        }

        if (_map.Chapters.Count == 0)
        {
            RouteTitle = "";
            Status = "The map needs the game data: point Settings at your Mewgenics installation.";
            TeamSummary = "";
            ThreatSummary = "";
            return;
        }

        if (Route.Count == 0)
        {
            RouteTitle = "No route";
            Status = _map.Unlocked.Count == 0
                ? "Your save has not unlocked any area yet (the Alley opens after your first real adventure)."
                : "Click an area you have unlocked to plan a route to it.";
            TeamSummary = "";
            ThreatSummary = "";
            return;
        }

        var names = Route.Select(id => _map.Find(id)?.Name ?? id).ToList();
        RouteTitle = string.Join("  →  ", names);
        var profile = PathGuide.Profile(_map, Route, colony.Catalog);
        Status = Inv($"Act {_map.Find(Route[0])?.Act}, {Route.Count} area{(Route.Count == 1 ? "" : "s")}. Click another area to change the route; areas you have not unlocked are greyed out and locked.");
        var catAbilities = colony.Catalog.AllAbilities.Where(a => a.Class is not null)
            .GroupBy(a => a.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var options = _options();
        var health = options.Difficulty?.BossHealth ?? 1;
        var result = PathGuide.Suggest(colony, profile, options);
        _ = ForecastAsync(result, colony, options.Difficulty);
        foreach (var w in PathGuide.Warnings(result, options))
        {
            Warnings.Add(w);
        }

        foreach (var e in profile.Encounters)
        {
            var enemies = e.Encounter.Enemies.Select(id => colony.Catalog.Enemy(id)).OfType<EnemyInfo>().ToList();
            var hp = enemies.Where(x => x.Health is not null).Select(x => Inv($"{x.Name} {Math.Round((x.Health ?? 0) * health)} HP")).ToList();
            var ready = result.Readiness.FirstOrDefault(r => r.Fight.Chapter.Id == e.Chapter.Id && r.Fight.Encounter.Id == e.Encounter.Id);
            var pool = profile.Encounters.Count(o => o.Chapter == e.Chapter && o.Encounter.Kind == e.Encounter.Kind && o.Available);
            Fights.Add(new RouteFightRow(e.Chapter.Name, e.Encounter.Name, e.Encounter.Kind == EncounterKind.Boss ? "Boss" : "Miniboss",
                !e.Available ? "not unlocked yet" : e.Chance >= 0.999 ? "always" : Inv($"{e.Chance:P0}"), string.Join(", ", hp), e.Portraits)
            {
                Available = e.Available,
                Pool = PoolText(e, pool),
                Enemies = [.. enemies.Select(x => Detail(x, colony.Catalog, catAbilities, health))],
                Quote = e.Encounter.Quotes.Count > 0 ? "“" + e.Encounter.Quotes[0] + "”" : null,
                Note = EnemyNotes.For(e.Chapter.Id, e.Encounter.Id),
                Answers = ready is null ? [] : [.. ready.Answers.Select(Answer)],
                Prepared = ready is null ? "" : Inv($"Team has {ready.Answers.Count(a => a.Sure)} of {ready.Answers.Count} answers"),
                PreparedKind = ready is null || ready.Share >= 0.75 ? ReasonKind.Good : ready.Share < 0.5 ? ReasonKind.Bad : ReasonKind.Mixed,
            });
        }

        SelectedFight = wasOpen is null ? null : Fights.FirstOrDefault(r => r.Name == wasOpen.Name && r.Chapter == wasOpen.Chapter);

        foreach (var t in profile.Threats)
        {
            Threats.Add(t);
        }

        ThreatSummary = Inv($"Boss health on this route: up to {Math.Round(profile.BossHealth * health)} HP in all{(options.Difficulty is { Level: > 0 } d ? " on " + d.Name : "")}. The team above is chosen to answer each of these fights, the one it is least prepared for counted extra.");

        if (result.Team is { } team)
        {
            foreach (var m in team.Members)
            {
                var roles = HouseDefence.RolesOf(m.Cat, m.Class, colony.Catalog).Roles;
                var roleText = roles == TeamRole.None ? m.Class.Name : Inv($"{m.Class.Name} · {HouseDefence.RoleNames(roles)}");
                Team.Add(new TeamMemberRow(m.Cat.Id, m.Cat.Name, m.Class.Id, roleText, m.Total.ToString("0.00", CultureInfo.CurrentCulture),
                    Inv($"#{m.Rank} of {m.Candidates} for {m.Class.Name}"), m.Explain(), m.Notes) { Sex = m.Cat.Record.Sex });
            }

            TeamSummary = Inv($"Score {team.Score + team.Bonus:0.00}: the cats in their classes {team.Score:0.00} (stats, abilities, passives, health), plus {team.Bonus:0.00} of {FightPlan.ReadinessWeight + FightPlan.WeakestWeight:0} for what they can answer in the fights below.")
                + (result.Readiness.Count == 0 ? "" : Inv($" They have {result.Readiness.Sum(r => r.Answers.Count(a => a.Sure))} of {result.Readiness.Sum(r => r.Answers.Count)} answers already."));
        }
        else
        {
            TeamSummary = options.Classes.Count == 0
                ? "Tick the classes you have unlocked (left)."
                : "No cat can go on an adventure now (collarless, in the house, not retired, not a kitten).";
        }

        foreach (var o in result.Others)
        {
            Others.Add(new RouteRoleRow(o.Class.Id, o.Class.Name, o.InTeam ? (o.Need.Length > 0 ? o.Need + ". In the team above." : "In the team above.") : o.Need,
                o.InTeam, [.. o.Cats.Select(c => new RouteCatRow(c.Cat.Id, c.Cat.Name, c.Score.ToString("0.00", CultureInfo.CurrentCulture),
                    string.Join(Environment.NewLine, c.Brings.Append(string.Join(", ", c.Route.Parts)).Where(x => x.Length > 0))) { Sex = c.Cat.Record.Sex })]));
        }
    }

    /// <summary>One thing that helps in a fight: green when a cat has it, amber when a class may be offered it, red when nobody can.</summary>
    private static PairReason Answer(NeedAnswer a)
    {
        var from = a.Need.FromWiki ? " (wiki)" : "";
        return a.Describe(a.Need.Label + from);
    }

    /// <summary>How the fight gets into its chapter's pool and how likely it is, for the detail card.</summary>
    private string PoolText(RouteEncounter e, int open)
    {
        var kind = e.Encounter.Kind == EncounterKind.Boss ? "boss" : "miniboss";
        var where = e.Encounter.Kind == EncounterKind.Boss ? "ends with one boss" : "has one miniboss fight";
        if (e.Encounter.Gate is { } g)
        {
            var chapter = g.CompleteChapter is { } c ? _map.Find(c)?.Name ?? c : null;
            var how = g.UnlockId.StartsWith("class_unlock_", StringComparison.Ordinal)
                ? Inv($"unlocks with the {g.UnlockId["class_unlock_".Length..]} class{(chapter is null ? "" : $" (complete {chapter})")}")
                : chapter is null ? "has to be unlocked"
                : g.Repeat == 1 ? Inv($"joins the pool once you have completed {chapter}")
                : Inv($"joins the pool once you have completed {chapter} {g.Repeat} times (your save: {Math.Min(e.Progress, g.Repeat)} of {g.Repeat})");
            if (!e.Available)
            {
                return Inv($"Not unlocked in your save: this {kind} {how}. Until then it cannot be met.");
            }

            return Inv($"This {kind} {how}; your save has unlocked it. {e.Chapter.Name} {where}, picked at random from {open} possible: {e.Chance:P0} each.");
        }

        return open <= 1
            ? Inv($"{e.Chapter.Name} {where}, and this is the only one your save can meet there: always.")
            : Inv($"{e.Chapter.Name} {where}, picked at random from {open} possible: {e.Chance:P0} each.");
    }

    /// <summary>
    /// An enemy as the game data describes it: the game's own description, its passives and the statuses its abilities
    /// apply with the game's tooltips and icons, each ability with what it does, and what its passives make it weak or
    /// immune to.
    /// </summary>
    private static EnemyDetailRow Detail(EnemyInfo enemy, IGameCatalog catalog, IReadOnlyDictionary<string, AbilityInfo> catAbilities, double health)
    {
        var facts = new List<string>();
        if (enemy.Health is { } hp)
        {
            facts.Add(Inv($"{Math.Round(hp * health)} HP"));
        }

        if (enemy.ExtraTurns > 0)
        {
            facts.Add(Inv($"{enemy.ExtraTurns + 1} turns a round"));
        }

        if (enemy.Large)
        {
            facts.Add("large");
        }

        if (enemy.Tag is { Length: > 0 } tag)
        {
            facts.Add(Inv($"counts as {tag}"));
        }

        var passives = enemy.Passives
            .Select(p => (p, k: catalog.Keyword(p.Key)))
            .Where(x => x.k is not null && x.k.Describe(x.p.Value) is { Length: > 0 })
            .Select(x => new DetailLine(x.p.Value is { Length: > 0 } v && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? Inv($"{x.k!.Name} {v}") : x.k!.Name,
                x.k.Describe(x.p.Value)!)
            {
                Icon = new IconRef(GameIconKind.Status, x.p.Key, Title: x.k.Name, Description: x.k.Describe(x.p.Value))
                {
                    Next = new IconRef(GameIconKind.Passive, x.p.Key, IconFrame.Passive, Title: x.k.Name),
                },
                Glyph = "◆",
            })
            .ToList();
        var statuses = new SortedDictionary<string, DetailLine>(StringComparer.OrdinalIgnoreCase);
        var abilities = new List<DetailLine>();
        foreach (var id in enemy.Abilities.Where(a => a != "DefaultMove"))
        {
            var a = catalog.Ability(id);
            var parts = new List<string>();
            var damage = a?.Functions.HasFlag(AbilityFunction.Damage) == true;
            if (damage)
            {
                parts.Add(a!.Elements.Count > 0 ? Inv($"{string.Join(" and ", a.Elements)} damage") : "damage");
            }

            string? firstStatus = null;
            foreach (var effect in a?.Effects ?? new HashSet<string>())
            {
                if (catalog.Keyword(effect) is { } k)
                {
                    parts.Add(Inv($"applies {k.Name}"));
                    firstStatus ??= effect;
                    statuses.TryAdd(k.Name, new DetailLine(k.Name, k.Describe(null) ?? "")
                    {
                        Icon = new IconRef(GameIconKind.Status, effect, Title: k.Name, Description: k.Describe(null)),
                        Glyph = "●",
                    });
                }
            }

            if (a?.Knockback == true)
            {
                parts.Add("knockback");
            }

            var text = a?.Description is { Length: > 0 } d ? d : "";
            var facts2 = parts.Count > 0 ? string.Join(", ", parts) : "";
            abilities.Add(new DetailLine(a?.Name ?? id,
                text.Length > 0 && facts2.Length > 0 ? text + " (" + facts2 + ")" : text.Length > 0 ? text : facts2.Length > 0 ? char.ToUpper(facts2[0], CultureInfo.CurrentCulture) + facts2[1..] + "." : "No details in the game data.")
            {
                Icon = AbilityIcon(id, a, catalog, catAbilities, firstStatus),
                Glyph = damage ? "⚔" : "✦",
            });
        }

        var (weak, resists) = Traits(enemy);
        var description = enemy.Description?.Replace("{buddyname}", "one of your cats", StringComparison.Ordinal);
        return new EnemyDetailRow(enemy.Name, enemy.Portrait, string.Join(" · ", facts), passives, abilities, [.. statuses.Values.Where(s => s.Text.Length > 0)])
        {
            Description = description,
            DataWeak = weak,
            DataResists = resists,
        };
    }

    /// <summary>
    /// The game's icon for an enemy move, in order: its own (ability_icons.swf), the ability its id names before an
    /// underscore (BearTrap_Enemy → BearTrap), the cats' ability of the same name, the icon of the first status it applies.
    /// Most boss moves have none of these: the game shows them without an icon.
    /// </summary>
    private static IconRef AbilityIcon(string id, AbilityInfo? a, IGameCatalog catalog, IReadOnlyDictionary<string, AbilityInfo> catAbilities, string? status)
    {
        var chain = new List<IconRef> { new(GameIconKind.Ability, a?.Icon ?? id, IconFrame.Ability, Title: a?.Name ?? id, Description: a?.Description) };
        if (id.IndexOf('_', StringComparison.Ordinal) is > 0 and var cut && catalog.Ability(id[..cut]) is { } stem)
        {
            chain.Add(new IconRef(GameIconKind.Ability, stem.Icon ?? stem.Id, IconFrame.Ability, Title: a?.Name ?? id));
        }

        if (a?.Name.TrimEnd('+') is { Length: > 0 } name && (catAbilities.GetValueOrDefault(name) ?? catAbilities.GetValueOrDefault(name + "+")) is { } same)
        {
            chain.Add(new IconRef(GameIconKind.Ability, same.Icon ?? same.Id, IconFrame.Ability, Title: a.Name));
        }

        if (status is not null)
        {
            chain.Add(new IconRef(GameIconKind.Status, status, Title: a?.Name ?? id));
        }

        var icon = chain[^1];
        for (var i = chain.Count - 2; i >= 0; i--)
        {
            icon = chain[i] with { Next = icon };
        }

        return icon;
    }

    /// <summary>What the enemy's passives make it weak to or protect it from (game data, as Path Guide reads it: BREEDING_FORMULAS.md §26).</summary>
    private static (IReadOnlyList<string> Weak, IReadOnlyList<string> Resists) Traits(EnemyInfo enemy)
    {
        var weak = new List<string>();
        var resists = new List<string>();
        if (enemy.HasPassive("Undead"))
        {
            weak.Add("Undead: Holy damage hurts it");
        }

        if (enemy.PassiveValue("ElementWeakness") is { Length: > 0 } w)
        {
            weak.Add(Inv($"Weak to {w}"));
        }

        foreach (var key in new[] { "ElementImmune", "TileElementDamageImmunity" })
        {
            if (enemy.PassiveValue(key) is { Length: > 0 } el && el != "Creep")
            {
                resists.Add(Inv($"Immune to {el}"));
            }
        }

        if (enemy.PassiveValue("StatusImmunity") is { Length: > 0 } st)
        {
            resists.Add(Inv($"Immune to {st}"));
        }

        if (enemy.HasPassive("StunImmunity") || enemy.HasPassive("CCImmunity"))
        {
            resists.Add(enemy.HasPassive("CCImmunity") ? "Immune to stuns, freezing and other crowd control" : "Cannot be stunned");
        }

        if (enemy.HasPassive("DebuffImmunity"))
        {
            resists.Add("Immune to debuffs");
        }

        if (enemy.HasPassive("GoopImmunity"))
        {
            resists.Add("Immune to goop");
        }

        if (enemy.HasPassive("ChanceToBackflip"))
        {
            resists.Add("May backflip away from attacks");
        }

        if (enemy.PassiveValue("Brace") is { Length: > 0 } brace)
        {
            resists.Add(Inv($"Brace {brace}: takes {brace} less damage from every hit, so few strong hits beat many weak ones"));
        }

        if (enemy.HasPassive("Thorns"))
        {
            resists.Add("Thorns: hitting it up close hurts");
        }

        return (weak, resists);
    }

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.CurrentCulture);
}
