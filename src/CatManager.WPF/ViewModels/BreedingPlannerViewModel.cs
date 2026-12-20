using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Breeding.Genetics;
using CatManager.Breeding.Inheritance;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

/// <summary>A fact with the confidence label of the formula behind it.</summary>
public sealed record FactRow(string Key, string Value, string Confidence, string Tooltip);

/// <summary>One base stat of the two parents and the kitten.</summary>
public sealed record OffspringStatRow(
    string Stat,
    int A,
    int B,
    string ChanceA,
    string ChanceB,
    string Expected,
    string Range,
    string AtLeastTarget,
    string Simulated,
    int Better,
    Portraits.IconRef? Icon = null)
{
    public bool AIsBetter => Better < 0;
    public bool BIsBetter => Better > 0;
}

/// <summary>An ability, passive or disorder the kitten may get.</summary>
public sealed record OffspringTraitRow(string Name, string From, string Chance, double Value, string Simulated, string Note, Portraits.IconRef? Icon = null);

/// <summary>An ability, passive or disorder of a parent, with its game icon.</summary>
public sealed record TraitChip(string Name, Portraits.IconRef Icon, bool IsNegative = false);

/// <summary>One body part group.</summary>
/// <param name="IconA">Parent A's part, drawn as on the cat (with a mutation or defect it shows it); null when unavailable.</param>
public sealed record PartRow(string Part, string A, string B, string Outcomes, string Mutation, string Defect, string Simulated, string Note, Portraits.IconRef? IconA = null, Portraits.IconRef? IconB = null);

/// <summary>A breeding room in the room picker; a null Room means "enter Stimulation by hand".</summary>
public sealed record RoomChoice(string? Room, string Display, int? Stimulation);

/// <summary>What one parent brings.</summary>
public sealed record ParentCard(
    string Title,
    string Class,
    string Inbreeding,
    string Pedigree,
    string Actives,
    string Passives,
    string Disorders,
    string Mutations,
    IReadOnlyList<TraitChip> ActiveChips,
    IReadOnlyList<TraitChip> PassiveChips,
    IReadOnlyList<TraitChip> DisorderChips,
    CatAppearance Appearance,
    CatAppearance? LiveAppearance,
    string? IdleAnimation,
    bool Dead = false)
{
    /// <summary>Drawn as the game's sex icon after the title.</summary>
    public Sex? Sex { get; init; }
}

/// <summary>
/// Breeding Planner: pick two cats and a room Stimulation, see what a kitten can inherit and with which chance,
/// computed exactly from the documented rules (BREEDING_FORMULAS.md §7–§14) and optionally checked by Monte Carlo.
/// </summary>
public sealed partial class BreedingPlannerViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private BreedingPrediction? _prediction;
    private SimulationResult? _simulation;
    private bool _suspend;

    private readonly SettingsService _settings;
    private readonly Random _rng = new();
    private string? _humorKey;
    private bool _humorOn;

    public BreedingPlannerViewModel(ColonyService colony, SettingsService settings)
    {
        _colony = colony;
        _settings = settings;
        _humorOn = _settings.Current.Humor;
        _settings.Changed += (_, _) =>
        {
            if (_settings.Current.Humor == _humorOn)
            {
                return;
            }

            _humorOn = _settings.Current.Humor;
            _humorKey = null;
            if (_prediction is { } p)
            {
                Humor(p);
            }
        };
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                OnColonyChanged();
            }
        };
        OnColonyChanged();
    }

    public ObservableCollection<CatChoice> Choices { get; } = [];
    public ObservableCollection<FactRow> Facts { get; } = [];
    public ObservableCollection<OffspringStatRow> Stats { get; } = [];
    public ObservableCollection<OffspringTraitRow> Actives { get; } = [];
    public ObservableCollection<OffspringTraitRow> Passives { get; } = [];
    public ObservableCollection<OffspringTraitRow> Disorders { get; } = [];
    public ObservableCollection<PartRow> Parts { get; } = [];
    public ObservableCollection<string> Notes { get; } = [];
    public ObservableCollection<RoomChoice> RoomChoices { get; } = [];
    public ObservableCollection<FactRow> MutationCounts { get; } = [];
    public IReadOnlyList<int> SampleOptions { get; } = [10_000, 100_000, 1_000_000];
    public IReadOnlyList<int> TargetOptions { get; } = Enumerable.Range(1, 12).ToList();

    [ObservableProperty] public partial CatChoice? ParentA { get; set; }
    [ObservableProperty] public partial CatChoice? ParentB { get; set; }

    /// <summary>The room's Stimulation as typed. Empty means unknown, and then nothing is predicted.</summary>
    [ObservableProperty] public partial string StimulationText { get; set; } = "";

    /// <summary>The breeding room; choosing one fills <see cref="StimulationText"/> from its furniture.</summary>
    [ObservableProperty] public partial RoomChoice? SelectedRoom { get; set; }

    [ObservableProperty] public partial string RoomSummary { get; private set; } = "";
    [ObservableProperty] public partial string MutationSummary { get; private set; } = "";
    [ObservableProperty] public partial int TargetStat { get; set; } = 7;
    [ObservableProperty] public partial int Samples { get; set; } = 100_000;
    [ObservableProperty] public partial bool HasPrediction { get; private set; }
    [ObservableProperty] public partial string Message { get; private set; } = "";
    [ObservableProperty] public partial string Warning { get; private set; } = "";
    [ObservableProperty] public partial ParentCard? CardA { get; private set; }
    [ObservableProperty] public partial ParentCard? CardB { get; private set; }
    [ObservableProperty] public partial string TotalSummary { get; private set; } = "";
    [ObservableProperty] public partial string ActiveSummary { get; private set; } = "";
    [ObservableProperty] public partial string PassiveSummary { get; private set; } = "";
    [ObservableProperty] public partial string DisorderSummary { get; private set; } = "";
    [ObservableProperty] public partial string PartSummary { get; private set; } = "";
    [ObservableProperty] public partial double Progress { get; private set; }
    [ObservableProperty] public partial bool IsSimulating { get; private set; }
    [ObservableProperty] public partial string SimulationSummary { get; private set; } = "";

    /// <summary>Opens the planner with these parents (from other pages).</summary>
    public void SetParents(CatId? a, CatId? b)
    {
        _suspend = true;
        if (a is { } ia)
        {
            ParentA = Choices.FirstOrDefault(c => c.Id == ia) ?? ParentA;
        }

        if (b is { } ib)
        {
            ParentB = Choices.FirstOrDefault(c => c.Id == ib) ?? ParentB;
        }

        _suspend = false;
        ParentsChanged();
    }

    partial void OnParentAChanged(CatChoice? value) => ParentsChanged();
    partial void OnParentBChanged(CatChoice? value) => ParentsChanged();

    partial void OnStimulationTextChanged(string value)
    {
        if (!_suspend && SelectedRoom is { Stimulation: { } s } && value.Trim() != s.ToString(CultureInfo.InvariantCulture))
        {
            _suspend = true;
            SelectedRoom = RoomChoices.FirstOrDefault(r => r.Room is null);
            _suspend = false;
        }

        Recompute();
    }

    partial void OnSelectedRoomChanged(RoomChoice? value)
    {
        if (_suspend)
        {
            return;
        }

        if (value is { Stimulation: { } s })
        {
            _suspend = true;
            StimulationText = s.ToString(CultureInfo.InvariantCulture);
            _suspend = false;
        }

        Recompute();
    }

    /// <summary>When both parents stand in the same room, that room is where the game would breed them: pick it.</summary>
    private void ParentsChanged()
    {
        if (_suspend)
        {
            return;
        }

        if (_colony.Rooms is { } rooms && ParentA is { } a && ParentB is { } b
            && rooms.RoomOf(a.Id) is { } ra && rooms.RoomOf(b.Id) == ra
            && RoomChoices.FirstOrDefault(r => r.Room == ra.Room) is { } choice)
        {
            if (SelectedRoom != choice)
            {
                SelectedRoom = choice;
                return;
            }
        }

        Recompute();
    }
    partial void OnTargetStatChanged(int value) => Recompute();

    [RelayCommand]
    private void Swap()
    {
        _suspend = true;
        (ParentA, ParentB) = (ParentB, ParentA);
        _suspend = false;
        Recompute();
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task SimulateAsync(CancellationToken ct)
    {
        if (_prediction is not { } p)
        {
            return;
        }

        IsSimulating = true;
        Progress = 0;
        SimulationSummary = "Simulating…";
        var progress = new Progress<double>(v => Progress = v);
        var seed = Environment.TickCount;
        var samples = Samples;
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = await Task.Run(() => KittenSimulator.Run(p.A, p.B, p.Conditions, samples, seed, progress, ct), CancellationToken.None);
            if (!ReferenceEquals(_prediction, p))
            {
                return; // inputs changed while running
            }

            _simulation = result;
            Fill(p);
            var (diff, what) = LargestDifference(p, result);
            SimulationSummary = result.Cancelled
                ? $"Cancelled after {result.Samples:N0} kittens."
                : string.Create(CultureInfo.InvariantCulture,
                    $"{result.Samples:N0} simulated kittens in {sw.Elapsed.TotalSeconds:0.0} s (seed {seed}). Largest difference from the calculation: {diff * 100:0.00} percentage points ({what}); expected noise at this sample size is up to about {3 * 50 / Math.Sqrt(result.Samples):0.00}.");
        }
        finally
        {
            IsSimulating = false;
        }
    }

    private void OnColonyChanged()
    {
        var keepA = ParentA?.Id;
        var keepB = ParentB?.Id;
        _suspend = true;
        Choices.Clear();
        if (_colony.Colony is { } colony)
        {
            foreach (var c in colony.Cats.Values.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Id))
            {
                Choices.Add(new CatChoice(c.Id, $"{c.Name} (#{c.Id}) – {Formatting.Status(c.Whereabouts)}") { Sex = c.Record.Sex });
            }
        }

        var keepRoom = SelectedRoom?.Room;
        RoomChoices.Clear();
        RoomChoices.Add(new RoomChoice(null, "Enter Stimulation by hand", null));
        if (_colony.Rooms is { } rooms)
        {
            foreach (var r in rooms.Rooms)
            {
                RoomChoices.Add(new RoomChoice(r.Room, string.Create(CultureInfo.InvariantCulture, $"{r.DisplayName} – Stimulation {r.Stimulation}{(r.IsComplete ? "" : " (incomplete)")}, {r.Cats.Count} cats"), r.Stimulation));
            }
        }

        SelectedRoom = RoomChoices.FirstOrDefault(r => r.Room == keepRoom) ?? RoomChoices[0];
        if (SelectedRoom.Stimulation is { } st)
        {
            StimulationText = st.ToString(CultureInfo.InvariantCulture);
        }

        ParentA = Choices.FirstOrDefault(c => c.Id == keepA);
        ParentB = Choices.FirstOrDefault(c => c.Id == keepB);
        _suspend = false;
        ParentsChanged();
    }

    private void Recompute()
    {
        if (_suspend)
        {
            return;
        }

        _prediction = null;
        _simulation = null;
        SimulationSummary = "";
        Progress = 0;
        Clear();
        var colony = _colony.Colony;
        var kin = _colony.Kinship;
        CardA = colony is not null && ParentA is { } pa && colony.Cats.TryGetValue(pa.Id, out var oa) ? Card(oa, colony, kin) : null;
        CardB = colony is not null && ParentB is { } pb && colony.Cats.TryGetValue(pb.Id, out var ob) ? Card(ob, colony, kin) : null;
        Warning = "";
        RoomSummary = DescribeRoom(Room());

        if (colony is null || kin is null)
        {
            Message = "No save loaded.";
            HasPrediction = false;
            return;
        }

        if (ParentA is null || ParentB is null)
        {
            Message = "Choose two cats.";
            HasPrediction = false;
            return;
        }

        if (ParentA.Id == ParentB.Id)
        {
            Message = "Choose two different cats.";
            HasPrediction = false;
            return;
        }

        if (!int.TryParse(StimulationText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stim))
        {
            Message = "Enter the breeding room's Stimulation (shown in the game's room overview). It changes almost every chance, so nothing is calculated until it is known.";
            HasPrediction = false;
            return;
        }

        var ca = colony.Cats[ParentA.Id];
        var cb = colony.Cats[ParentB.Id];
        if (ca.Record.Sex == cb.Record.Sex && ca.Record.Sex != Sex.Neutral)
        {
            Warning = "Two cats of the same sex do not produce a kitten in the game (Breeding wiki). The figures below show what a kitten would inherit if they could.";
        }

        var a = ParentGenetics.From(ca.Record, colony.Catalog);
        var b = ParentGenetics.From(cb.Record, colony.Catalog);
        var conditions = new BreedingConditions(stim, kin.Kinship(ca.Id, cb.Id), ParentGenetics.InbreedingDisorderPool(colony.Catalog));
        if (Room() is { BreedingSuppressed: true } suppressed)
        {
            Warning = (Warning + " " + $"{suppressed.DisplayName} has furniture that stops breeding (BreedSuppression, e.g. the Idol of Chastity).").Trim();
        }

        _prediction = InheritanceCalculator.Predict(a, b, conditions);
        Fill(_prediction);
        Message = "";
        HasPrediction = true;
    }

    private void Clear()
    {
        Facts.Clear();
        Stats.Clear();
        Actives.Clear();
        Passives.Clear();
        Disorders.Clear();
        Parts.Clear();
        Notes.Clear();
        TotalSummary = ActiveSummary = PassiveSummary = DisorderSummary = PartSummary = "";
    }

    /// <summary>The app's comment on the kitten's inbreeding; null when humour is off.</summary>
    [ObservableProperty]
    public partial string? InbreedingQuip { get; private set; }

    /// <summary>A breeding tip of Tink, read from the game (the inbreeding tip when the kitten would be inbred); null when humour is off.</summary>
    [ObservableProperty]
    public partial Analytics.HumorLine? BreederTip { get; private set; }

    private void Humor(BreedingPrediction p)
    {
        var coi = p.Conditions.Inbreeding;
        var key = string.Create(CultureInfo.InvariantCulture, $"{p.A.Name}|{p.B.Name}|{coi}");
        if (key == _humorKey)
        {
            return;
        }

        _humorKey = key;
        if (!_settings.Current.Humor || _colony.Colony?.Catalog is not { } catalog)
        {
            InbreedingQuip = null;
            BreederTip = null;
            return;
        }

        InbreedingQuip = Analytics.ColonyHumor.InbreedingQuip(coi);
        BreederTip = Analytics.ColonyHumor.Tip(catalog, _rng, Analytics.ColonyHumor.BreedingTopics, preferFirst: coi >= 0.10, npc: "Tink");
    }

    private void Fill(BreedingPrediction p)
    {
        Clear();
        Humor(p);
        var catalog = _colony.Colony?.Catalog;
        var sim = _simulation;
        string Sim(double? v) => v is { } x ? Pct(x) : "";
        string From(Origin o) => o switch
        {
            Origin.ParentA => p.A.Name,
            Origin.ParentB => p.B.Name,
            Origin.Both => "both",
            _ => "random",
        };

        var c = p.Conditions;
        var risk = InbreedingRiskScale.Label(InbreedingRiskScale.Of(c.Inbreeding));
        Facts.Add(new("Kitten's inbreeding", $"{Pct(c.Inbreeding)} – {risk}", "VERIFIED", "Wright's coefficient with the game's own algorithm; the category is descriptive only."));
        var room = Room();
        Facts.Add(room is not null
            ? new("Stimulation", c.Stimulation.ToString(CultureInfo.InvariantCulture), "ESTIMATED", "Sum of the Stimulation values of the furniture in " + room.DisplayName + " (game data). Compare with the room overview in the game.")
            : new("Stimulation", c.Stimulation.ToString(CultureInfo.InvariantCulture), "entered", "As entered for the breeding room."));
        Facts.Add(new("Mutated part groups", string.Create(CultureInfo.InvariantCulture, $"expected {p.ExpectedMutatedGroups:0.00}, at most {p.MaxMutatedGroups}"), "DOCUMENTED",
            "Out of 10 groups (5 single parts and 5 left/right pairs). Symmetry makes 10 the cap, as the Breeding wiki says."));
        Facts.Add(new("Twins", p.TwinChance is { } tw ? Pct(tw) : "unknown", "DOCUMENTED", "Fertility product − 1 (Breeding wiki). Each cat's fertility is stored in the save."));
        Facts.Add(new("Any disorder", Pct(p.AnyDisorderChance), "DOCUMENTED", "15 % per parent with a disorder, plus the inbreeding disorder; treated as independent events."));
        Facts.Add(new("New birth defect", Pct(p.NewBirthDefectChance), "DOCUMENTED", "1.5 × inbreeding when inbreeding is above 5 % (datamined, game 1.1.21039)."));

        for (var i = 0; i < p.Stats.Count; i++)
        {
            var s = p.Stats[i];
            var simText = sim is null || s.FromA == s.FromB ? "" : $"{Pct(sim.StatValues[i].GetValueOrDefault(s.FromA))} / {Pct(sim.StatValues[i].GetValueOrDefault(s.FromB))}";
            Stats.Add(new OffspringStatRow(Formatting.StatShort(s.Stat), s.FromA, s.FromB,
                s.FromA == s.FromB ? "–" : Pct(s.ChanceFromA), s.FromA == s.FromB ? "–" : Pct(s.ChanceFromB),
                s.Expected.ToString("0.00", CultureInfo.InvariantCulture), s.Min == s.Max ? $"{s.Min}" : $"{s.Min}–{s.Max}",
                Pct(s.ChanceAtLeast(TargetStat)), simText, s.FromA.CompareTo(s.FromB) * -1, Portraits.UiIcons.Stat(s.Stat)));
        }

        var expected = p.ExpectedTotal;
        var atLeastAll = p.Stats.Aggregate(1.0, (acc, s) => acc * s.ChanceAtLeast(TargetStat));
        TotalSummary = string.Create(CultureInfo.InvariantCulture,
            $"Total base stats {p.TotalBaseStats.Keys.Min()}–{p.TotalBaseStats.Keys.Max()}, expected {expected:0.00}. Chance that every stat is at least {TargetStat}: {Pct(atLeastAll)}. Each stat comes from one parent; nothing is averaged.");

        foreach (var t in p.Actives)
        {
            Actives.Add(new OffspringTraitRow(t.Name, From(t.Origin), Pct(t.Chance), t.Chance, Sim(sim?.Actives.GetValueOrDefault(t.Id)), t.Note, Portraits.TraitIcons.Ability(catalog, t.Id)));
        }

        ActiveSummary = $"At least one active ability: {Pct(p.AnyActiveChance)} (first attempt {Pct(BreedingRules.FirstActiveChance(c.Stimulation))}, second {Pct(p.SecondActiveAttemptChance)}). " +
                        "The first inherited active replaces the random Collarless ability a kitten is born with." + (sim is null ? "" : $" Simulated: {Pct(sim.AnyActive)}.");

        foreach (var t in p.Passives)
        {
            Passives.Add(new OffspringTraitRow(t.Name, From(t.Origin), Pct(t.Chance), t.Chance, Sim(sim?.Passives.GetValueOrDefault(t.Id)), t.Note, Portraits.TraitIcons.Passive(catalog, t.Id)));
        }

        PassiveSummary = $"At least one passive: {Pct(p.AnyPassiveChance)} (one attempt at {Pct(BreedingRules.PassiveChance(c.Stimulation))})." + (sim is null ? "" : $" Simulated: {Pct(sim.AnyPassive)}.");

        foreach (var t in p.Disorders)
        {
            var fromParent = t.Origin != Origin.Random;
            var note = fromParent && t.Note.Length > 0 ? "15 % per parent that has it; also in the birth-defect pool"
                : fromParent ? "15 % per parent that has it"
                : "Birth-defect pool, drawn when the inbreeding roll succeeds";
            Disorders.Add(new OffspringTraitRow(t.Name, fromParent ? From(t.Origin) : "inbreeding", Pct(t.Chance), t.Chance, Sim(sim?.Disorders.GetValueOrDefault(t.Id)), note, Portraits.TraitIcons.Passive(catalog, t.Id)));
        }

        var pool = c.InbreedingDisorderPool;
        Disorders.Add(new OffspringTraitRow("Inbreeding roll succeeds (any pool disorder)", "inbreeding", Pct(p.InbreedingDisorderChance), p.InbreedingDisorderChance,
            Sim(sim?.InbreedingDisorder), pool is null
                ? "max(2 %, 0.4 × inbreeding − 6 %), only if fewer than two were inherited; game data unavailable, so the disorder is not named"
                : $"max(2 %, 0.4 × inbreeding − 6 %), only if fewer than two were inherited; draws one of the game's {pool.Count} birth_defects entries (listed twice = twice as likely)"));
        DisorderSummary = $"At least one disorder: {Pct(p.AnyDisorderChance)}." + (sim is null ? "" : $" Simulated: {Pct(sim.AnyDisorder)}.");

        var colony = _colony.Colony;
        var recA = colony is not null && ParentA is { } pa && colony.Cats.TryGetValue(pa.Id, out var oa) ? oa.Record : null;
        var recB = colony is not null && ParentB is { } pb && colony.Cats.TryGetValue(pb.Id, out var ob) ? ob.Record : null;
        Portraits.IconRef? PartIcon(CatManager.Core.Models.CatRecord? rec, PartGroup group, string text)
        {
            if (rec is null)
            {
                return null;
            }

            var look = CatManager.GameData.CatArt.CatLook.From(Portraits.CatColours.Of(rec) with { Worn = null });
            return Portraits.TraitIcons.Mutation(look, GroupSlot(group), $"{rec.Name}: {text}", null, Portraits.TraitIcons.BoxTint(catalog, rec.Collar, _settings.Current.ClassColours));
        }

        foreach (var part in p.Parts)
        {
            var outcomes = string.Join("  ·  ", part.Outcomes.Where(o => o.Chance >= 0.0005).Select(o => $"{o.Label} {Pct(o.Chance)}"));
            var simText = "";
            if (sim is not null)
            {
                var d = sim.Parts[part.Group];
                simText = string.Join("  ·  ", part.Outcomes.Where(o => o.Chance >= 0.0005).Select(o => Pct(d.GetValueOrDefault(o.Key))));
            }

            Parts.Add(new PartRow(PartName(part.Group), Describe(part.A), Describe(part.B), outcomes, Pct(part.MutationChance), Pct(part.DefectChance),
                simText, part.Uncertain ? "Part kinds unknown (no game data): split 50/50. " + part.Note : part.Note, PartIcon(recA, part.Group, Describe(part.A)), PartIcon(recB, part.Group, Describe(part.B))));
        }

        PartSummary = $"Each part is taken from one parent (mutations and defects compete by the Stimulation and inbreeding formulas), then left/right pairs are made identical, one part group in 55 may be rerolled to a new ordinary part, and inbreeding can add a birth defect ({Pct(p.NewBirthDefectChance)} for the kitten).";

        MutationCounts.Clear();
        double cumulative = 1;
        foreach (var (k, v) in p.MutatedGroups)
        {
            MutationCounts.Add(new FactRow(k.ToString(CultureInfo.InvariantCulture), Pct(v), $"at least {k}: {Pct(cumulative)}",
                sim is null ? "" : Pct(sim.MutatedGroups.GetValueOrDefault(k))));
            cumulative -= v;
        }

        var simMean = sim?.MutatedGroups.Sum(kv => kv.Key * kv.Value);
        MutationSummary = string.Create(CultureInfo.InvariantCulture,
            $"Number of the 10 part groups that end with a mutation: expected {p.ExpectedMutatedGroups:0.00}.{(simMean is { } m ? $" Simulated: {m:0.00}." : "")}");

        foreach (var n in p.Notes)
        {
            Notes.Add(n);
        }

        Notes.Add("Rules: mewgenics.wiki.gg Breeding page (edited 13 Sep 2026, game 1.1.21039), confidence DOCUMENTED; the birth-defect contest formula is datamined there. Where a defect lands, and that a rerolled part is ordinary (4 of 4 rerolls in your save), are ESTIMATED. See docs/BREEDING_FORMULAS.md.");
        Notes.Add("Checked against your save: every kitten's base stats are one parent's value (TESTED on 24 kittens, 168 stats).");
    }

    private CatManager.Breeding.Rooms.RoomStats? Room() => _colony.Rooms?.Find(SelectedRoom?.Room);

    private static string DescribeRoom(CatManager.Breeding.Rooms.RoomStats? r)
    {
        if (r is null)
        {
            return "";
        }

        var stim = r.Furniture.Where(f => f.Effect(Core.GameData.RoomStat.Stimulation) != 0)
            .Select(f => string.Create(CultureInfo.InvariantCulture, $"{f.Name} {f.Effect(Core.GameData.RoomStat.Stimulation):+0;-0}")).ToList();
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{r.DisplayName}: Stimulation {r.Stimulation} = {(stim.Count == 0 ? "no furniture with Stimulation" : string.Join(", ", stim))}. Comfort {r.Comfort} (crowding {r.CrowdingComfort}), Evolution {r.Evolution}, {r.Cats.Count} cats.");
        if (r.UnknownFurniture.Count > 0)
        {
            text += $" Unknown furniture (effects not counted): {string.Join(", ", r.UnknownFurniture)}.";
        }

        if (r.UnrecognisedFlags.Count > 0)
        {
            text += $" Pieces with unrecognised save flags, possibly rare and stronger: {string.Join(", ", r.UnrecognisedFlags)}.";
        }

        return text;
    }

    private static (double, string) LargestDifference(BreedingPrediction p, SimulationResult s)
    {
        var worst = (0.0, "");
        void Cmp(string what, double a, double b)
        {
            if (Math.Abs(a - b) > worst.Item1)
            {
                worst = (Math.Abs(a - b), what);
            }
        }

        Cmp("any active", p.AnyActiveChance, s.AnyActive);
        Cmp("any passive", p.AnyPassiveChance, s.AnyPassive);
        Cmp("any disorder", p.AnyDisorderChance, s.AnyDisorder);
        foreach (var t in p.Actives) Cmp(t.Name, t.Chance, s.Actives.GetValueOrDefault(t.Id));
        foreach (var t in p.Passives) Cmp(t.Name, t.Chance, s.Passives.GetValueOrDefault(t.Id));
        foreach (var t in p.Disorders) Cmp(t.Name, t.Chance, s.Disorders.GetValueOrDefault(t.Id));
        foreach (var (k, v) in p.TotalBaseStats) Cmp($"total {k}", v, s.TotalBaseStats.GetValueOrDefault(k));
        foreach (var (k, v) in p.MutatedGroups) Cmp($"{k} mutated groups", v, s.MutatedGroups.GetValueOrDefault(k));
        foreach (var part in p.Parts)
        {
            foreach (var o in part.Outcomes)
            {
                Cmp($"{PartName(part.Group)}: {o.Label}", o.Chance, s.Parts[part.Group].GetValueOrDefault(o.Key));
            }
        }

        return worst;
    }

    private static ParentCard Card(CatOverview c, ColonyModel colony, KinshipCalculator? kin)
    {
        var catalog = colony.Catalog;
        var r = c.Record;
        var g = ParentGenetics.From(r, catalog);
        var f = kin?.InbreedingOf(c.Id);
        var comp = kin is null ? null : PedigreeCompleteness.Of(kin, c.Id);
        string List<T>(IEnumerable<T> items, Func<T, string> text) => items.Any() ? string.Join(", ", items.Select(text)) : "none";
        return new ParentCard(
            r.Name,
            catalog.ClassName(r.Collar) ?? r.Collar,
            f is { } x ? Pct(x) : "unknown",
            comp is null ? "unknown" : comp.Confidence switch
            {
                PedigreeConfidence.Complete => $"complete, {comp.Depth} generation(s)",
                PedigreeConfidence.Partial => $"partial, {comp.Depth} generation(s)",
                _ => "no entry",
            },
            List(g.Actives, a => a.Name + (a.IsCollarless ? " (Collarless)" : "")),
            List(g.Passives, p => p.Name + (p.Level >= 2 ? "+" : "")),
            List(g.Disorders, d => d.Name),
            List(c.Mutations, m => $"{m.Part}: {m.Info?.Label ?? "#" + m.Index.ToString(CultureInfo.InvariantCulture)}"),
            [.. g.Actives.Select(a => new TraitChip(a.Name + (a.IsCollarless ? " (Collarless)" : ""), Portraits.TraitIcons.Ability(catalog, a.Id)))],
            [.. g.Passives.Select(p => new TraitChip(p.Name + (p.Level >= 2 ? "+" : ""), Portraits.TraitIcons.Passive(catalog, p.Id, p.Level)))],
            [.. g.Disorders.Select(d => new TraitChip(d.Name, Portraits.TraitIcons.Passive(catalog, d.Id, d.Level), IsNegative: true))],
            CatManager.WPF.Portraits.CatColours.Of(r),
            c.Whereabouts.Status is CatStatus.Dead ? null : CatManager.WPF.Portraits.CatColours.Of(r),
            catalog.Classes.FirstOrDefault(k => k.Id == r.Collar)?.IdleAnimation,
            c.Whereabouts.Status is CatStatus.Dead) { Sex = r.Sex };
    }

    private static string Describe(PartVersion v) => v.Kind switch
    {
        PartKind.Ordinary => "ordinary",
        PartKind.Mutation => v.Label,
        PartKind.BirthDefect => v.Label + " (defect)",
        _ => v.Label + " (?)",
    };

    /// <summary>The body part whose picture stands for a group (the left one of a pair; the body for the fur texture).</summary>
    private static CatManager.Core.Models.BodyPartSlot GroupSlot(PartGroup g) => g switch
    {
        PartGroup.Head => CatManager.Core.Models.BodyPartSlot.Head,
        PartGroup.Tail => CatManager.Core.Models.BodyPartSlot.Tail,
        PartGroup.Mouth => CatManager.Core.Models.BodyPartSlot.Mouth,
        PartGroup.Legs => CatManager.Core.Models.BodyPartSlot.Leg1,
        PartGroup.Arms => CatManager.Core.Models.BodyPartSlot.Arm1,
        PartGroup.Eyes => CatManager.Core.Models.BodyPartSlot.LeftEye,
        PartGroup.Eyebrows => CatManager.Core.Models.BodyPartSlot.LeftEyebrow,
        PartGroup.Ears => CatManager.Core.Models.BodyPartSlot.LeftEar,
        _ => CatManager.Core.Models.BodyPartSlot.Body,
    };

    private static string PartName(PartGroup g) => g switch
    {
        PartGroup.FurTexture => "Fur texture",
        _ => g.ToString(),
    };

    private static string Pct(double v) => (v * 100).ToString(v is > 0 and < 0.001 ? "0.000" : "0.0", CultureInfo.InvariantCulture) + " %";
}
