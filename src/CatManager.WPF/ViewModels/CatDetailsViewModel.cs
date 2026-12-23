using System.Collections.ObjectModel;
using System.Globalization;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Sync;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

public sealed record StatRow(string Name, int Base, int Levelling, int Injury, int Current, Portraits.IconRef? Icon = null)
{
    public string LevellingText => Levelling == 0 ? "" : Formatting.WithSign(Levelling);
    public string InjuryText => Injury == 0 ? "" : Formatting.WithSign(Injury);
}

/// <summary>A named thing with an optional description (ability, passive, mutation, item).</summary>
public sealed record TraitRow(string Name, string? Detail, string? Description, bool IsNegative = false, bool IsUnknown = false, Portraits.IconRef? Icon = null);

public sealed record KeyValueRow(string Key, string Value, Portraits.IconRef? Icon = null);

/// <summary>A link to another cat; <see cref="Id"/> null for pedigree-only ancestors without a record.</summary>
public sealed record CatLink(CatId Id, string Label, bool HasRecord);

public sealed partial class CatDetailsViewModel : ObservableObject
{
    private readonly ColonyService _colony;
    private readonly Portraits.PortraitService _portraits;
    private readonly SettingsService _settings;
    private readonly Random _rng = new();
    private bool _humorOn;
    private bool _loadingMetadata;

    public CatDetailsViewModel(ColonyService colony, Portraits.PortraitService portraits, SettingsService settings)
    {
        _colony = colony;
        _portraits = portraits;
        _settings = settings;
        _humorOn = _settings.Current.Humor;
        _settings.Changed += (_, _) =>
        {
            if (_settings.Current.Humor != _humorOn)
            {
                _humorOn = _settings.Current.Humor;
                NextQuote();
            }
        };
        _colony.MetadataChanged += (_, id) => OnMetadataChanged(id);
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Show(CurrentId);
            }
        };
    }

    /// <summary>What the cat says: a line of its class from the game, or the app's joke for a cat that is gone. Null when humour is off.</summary>
    [ObservableProperty]
    public partial Analytics.HumorLine? Quote { get; private set; }

    [RelayCommand]
    private void NextQuote()
    {
        var colony = _colony.Colony;
        if (!_settings.Current.Humor || colony is null || CurrentId is not { } id || !colony.Cats.TryGetValue(id, out var cat))
        {
            Quote = null;
            return;
        }

        Quote = cat.Whereabouts.Status is CatStatus.Dead or CatStatus.Departed
            ? Analytics.ColonyHumor.GoneLine(cat.Record.Name, cat.Whereabouts.Status, _rng)
            : Analytics.ColonyHumor.CatLine(colony.Catalog, cat.Record.Name, cat.Record.Collar, _rng);
    }

    public event EventHandler<CatId>? NavigateRequested;

    /// <summary>The user wants this cat's family tree.</summary>
    public event EventHandler<CatId>? ShowTreeRequested;

    /// <summary>The user wants this cat's life cycle.</summary>
    public event EventHandler<CatId>? LifeRequested;

    [RelayCommand]
    private void ShowLife()
    {
        if (CurrentId is { } id)
        {
            LifeRequested?.Invoke(this, id);
        }
    }

    public event EventHandler<CatId>? PhotoRequested;

    [RelayCommand]
    private void TakePhoto()
    {
        if (CurrentId is { } id)
        {
            PhotoRequested?.Invoke(this, id);
        }
    }

    [ObservableProperty] public partial CatId? CurrentId { get; private set; }
    [ObservableProperty] public partial bool HasCat { get; private set; }
    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Subtitle { get; private set; } = "";

    /// <summary>The cat's class id, for its class colour.</summary>
    [ObservableProperty] public partial string? CollarClass { get; private set; }

    /// <summary>The game's icon for the cat's sex.</summary>
    [ObservableProperty] public partial Portraits.IconRef? SexIcon { get; private set; }

    [ObservableProperty] public partial string? SexGlyph { get; private set; }
    [ObservableProperty] public partial string StatusText { get; private set; } = "";
    [ObservableProperty] public partial CatStatus StatusKind { get; private set; }
    [ObservableProperty] public partial string RetirementText { get; private set; } = "";
    [ObservableProperty] public partial Portraits.IconRef? RetirementIcon { get; private set; }
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial string TagsText { get; set; } = "";
    [ObservableProperty] public partial bool IsFavorite { get; set; }
    [ObservableProperty] public partial bool MetadataDirty { get; private set; }
    [ObservableProperty] public partial System.Windows.Media.ImageSource? Picture { get; private set; }
    [ObservableProperty] public partial string PictureStatus { get; private set; } = "";

    /// <summary>The look of a cat that is alive, for the animated picture; null for dead cats (they keep the still picture).</summary>
    [ObservableProperty] public partial CatAppearance? LiveAppearance { get; private set; }

    /// <summary>The idle animation of the cat's class (classes/*.gon, alt_animations), or null.</summary>
    [ObservableProperty] public partial string? IdleAnimation { get; private set; }

    public ObservableCollection<KeyValueRow> Facts { get; } = [];
    public ObservableCollection<StatRow> Stats { get; } = [];
    public ObservableCollection<TraitRow> Abilities { get; } = [];
    public ObservableCollection<TraitRow> Passives { get; } = [];
    public ObservableCollection<TraitRow> Disorders { get; } = [];
    public ObservableCollection<TraitRow> Mutations { get; } = [];
    public ObservableCollection<TraitRow> Equipment { get; } = [];
    public ObservableCollection<KeyValueRow> Injuries { get; } = [];
    public ObservableCollection<CatLink> Parents { get; } = [];
    public ObservableCollection<CatLink> Children { get; } = [];
    public ObservableCollection<CatLink> Siblings { get; } = [];
    public ObservableCollection<KeyValueRow> Relationships { get; } = [];

    public void Show(CatId? id)
    {
        CurrentId = id;
        foreach (var c in new System.Collections.IList[] { Facts, Stats, Abilities, Passives, Disorders, Mutations, Equipment, Injuries, Parents, Children, Siblings, Relationships })
        {
            c.Clear();
        }

        var colony = _colony.Colony;
        if (id is not { } catId || colony is null || !colony.Cats.TryGetValue(catId, out var cat))
        {
            HasCat = false;
            LiveAppearance = null;
            Quote = null;
            Title = colony is null ? "No save loaded" : "Select a cat in the registry";
            Subtitle = StatusText = RetirementText = "";
            RetirementIcon = null;
            LoadMetadata(null);
            return;
        }

        HasCat = true;
        var r = cat.Record;
        var catalog = colony.Catalog;
        var className = catalog.ClassName(r.Collar) ?? r.Collar;
        CollarClass = r.Collar;
        SexIcon = Portraits.TraitIcons.Sex(r.Sex);
        SexGlyph = Formatting.SexGlyph(r.Sex);
        Title = r.Name;
        Subtitle = $"{Formatting.Sex(r.Sex)} · {className} · Level {r.Level} · #{r.Id}";
        StatusText = Formatting.Status(cat.Whereabouts) + (cat.Whereabouts.Room is { } room ? " – " + Formatting.Room(room) : "");
        StatusKind = cat.Whereabouts.Status;
        RetirementText = Retirement.Of(r) == RetirementStatus.No ? "Not retired" : Retirement.Label(Retirement.Of(r));
        RetirementIcon = Portraits.UiIcons.Crown(r);

        string Inv(IFormattable v, string f = "") => v.ToString(f, CultureInfo.InvariantCulture);
        Facts.Add(new("Generation", cat.Generation is { } g ? Inv(g) : "unknown (no pedigree entry)"));
        Facts.Add(new("Pedigree depth", cat.PedigreeDepth is { } d ? $"{d} generation(s) recorded" : "unknown"));
        Facts.Add(new("Age", cat.AgeDays is { } age ? $"{age} days (born day {r.Birthday})" : $"born day {r.Birthday}"));
        Facts.Add(new("Class", className, Portraits.UiIcons.Class(r.Collar, className)));
        Facts.Add(new("Level", Inv(r.Level), Portraits.UiIcons.Level));
        Facts.Add(new("Life stage", r.Lifestage.ToString()));
        var retirement = Retirement.Of(r);
        Facts.Add(new("Retirement", retirement switch
        {
            RetirementStatus.SuperRetired => "Super Retired: beat a House Boss; cannot defend the house again, can still breed",
            RetirementStatus.Retired => "Retired: cannot go on adventures any more; can still defend the house",
            _ => "No: can still go on adventures",
        }, Portraits.UiIcons.Crown(r)));

        Facts.Add(new("HP", r.Campaign.Hp is { } hp ? Inv(hp) : "not set", Portraits.UiIcons.Health));
        Facts.Add(new("Inbreeding (game COI)", $"{Formatting.Percent(r.CoefficientOfInbreeding)} – {Descriptors.Label(Descriptors.Inbreeding(r.CoefficientOfInbreeding))}"));
        if (_colony.Kinship is { } kin)
        {
            var completeness = CatManager.Breeding.Genetics.PedigreeCompleteness.Of(kin, r.Id);
            var ours = kin.InbreedingOf(r.Id);
            Facts.Add(new("Inbreeding (Wright)", ours is { } o
                ? Formatting.Percent(o) + (Math.Abs(o - r.CoefficientOfInbreeding) < 1e-9 ? " – recomputed, same as the game" : " – recomputed, DIFFERS from the game")
                : "unknown (no pedigree entry)"));
            Facts.Add(new("Pedigree", completeness.Confidence switch
            {
                CatManager.Breeding.Genetics.PedigreeConfidence.Complete => $"complete to founders ({completeness.FounderLines} founder line(s))",
                CatManager.Breeding.Genetics.PedigreeConfidence.Partial => $"partial: {completeness.UnknownLines} line(s) stop at unrecorded cats",
                _ => "no entry",
            }));
        }

        Facts.Add(new("Orientation", $"{Descriptors.OrientationOf(r.Personality.Sexuality)} ({Inv(r.Personality.Sexuality, "0.00")})"));
        Facts.Add(new("Libido", Inv(r.Personality.Libido, "0.00")));
        Facts.Add(new("Aggression", Inv(r.Personality.Aggression, "0.00")));
        Facts.Add(new("Fertility", Inv(r.Personality.Fertility, "0.00")));
        if (r.DeathdayHouse is { } dd)
        {
            Facts.Add(new("Died", $"day {dd}"));
        }

        Facts.Add(new("Voice", $"{r.Appearance.Voice} (pitch {Inv(r.Appearance.VoicePitch, "0.00")})"));

        var h = r.Stats.Heritable;
        foreach (var k in Enum.GetValues<StatKind>())
        {
            Stats.Add(new StatRow(Formatting.StatShort(k), h[k], r.Stats.Levelling[k], r.Stats.Injuries[k], r.Stats.Current[k], Portraits.UiIcons.Stat(k)));
        }

        Stats.Add(new StatRow("Total", h.Total, r.Stats.Levelling.Total, r.Stats.Injuries.Total, r.Stats.Current.Total));

        foreach (var a in cat.ActiveAbilities)
        {
            var info = catalog.Ability(a);
            Abilities.Add(new TraitRow(info?.Name ?? a, info?.Name is null ? null : a, info?.Description, IsUnknown: info is null && catalog.IsAvailable, Icon: Portraits.TraitIcons.Ability(catalog, a)));
        }

        foreach (var a in r.Abilities.Basic.Where(a => !CatAbilities.IsEmpty(a)))
        {
            var info = catalog.Ability(a);
            Abilities.Add(new TraitRow((info?.Name ?? a) + " (basic)", a, info?.Description, Icon: Portraits.TraitIcons.Ability(catalog, a)));
        }

        foreach (var p in cat.Passives)
        {
            var info = catalog.Passive(p.Id);
            Passives.Add(new TraitRow(info?.Name ?? p.Id, $"{p.Id}, level {p.Level}", info?.Describe(p.Level), info?.IsDisorder == true, Icon: Portraits.TraitIcons.Passive(catalog, p.Id, p.Level)));
        }

        foreach (var p in cat.Disorders)
        {
            var info = catalog.Passive(p.Id);
            Disorders.Add(new TraitRow(info?.Name ?? p.Id, $"{p.Id}, level {p.Level}", info?.Describe(p.Level), IsNegative: true, Icon: Portraits.TraitIcons.Passive(catalog, p.Id, p.Level)));
        }

        // Pictures in the colours the cat is drawn in (its own, or its class's), in a box of its class colour or the game's grey.
        var look = CatManager.GameData.CatArt.CatLook.From(Portraits.CatColours.Of(r) with { Worn = null });
        var boxTint = Portraits.TraitIcons.BoxTint(catalog, r.Collar, _settings.Current.ClassColours);
        foreach (var m in cat.Mutations)
        {
            var mods = m.Info?.StatModifiers is { Count: > 0 } sm
                ? " · " + string.Join(", ", sm.Select(kv => $"{Formatting.StatShort(kv.Key)} {Formatting.WithSign(kv.Value)}"))
                : "";
            var kind = m.IsBirthDefect switch { true => "Birth defect", false => "Mutation", null => "Mutation table entry" };
            var title = $"{m.Part}: {m.Info?.Label ?? "#" + Inv(m.Index)}";
            var partSlot = Enum.TryParse<BodyPartSlot>(m.Part, out var ps) ? ps : BodyPartSlot.Body;
            Mutations.Add(new TraitRow(title, $"{kind} · {m.Group} {m.Index}{mods}", m.Info?.Description,
                IsNegative: m.IsBirthDefect == true, IsUnknown: m.Info is null, Icon: Portraits.TraitIcons.Mutation(look, partSlot, title, m.Info?.Description, boxTint)));
        }

        foreach (var e in r.Equipment)
        {
            if (e.Item is { } item)
            {
                var info = catalog.Item(item.Id);
                var rarity = info?.Rarity is { } rr ? " · " + rr.Replace('_', ' ') : "";
                Equipment.Add(new TraitRow($"{e.Slot}: {info?.Name ?? item.Id}", (item.UsesLeft < 0 ? "no use limit" : $"uses left {item.UsesLeft}") + rarity, info?.Description,
                    IsUnknown: info is null && catalog.IsAvailable, Icon: Portraits.TraitIcons.Item(catalog, item.Id)));
            }
        }

        for (var i = 0; i < r.Injuries.Counts.Count; i++)
        {
            if (r.Injuries.Counts[i] > 0)
            {
                Injuries.Add(new(CatInjuries.Names[i].Replace('_', ' '), Inv(r.Injuries.Counts[i]), Portraits.TraitIcons.Injury(i)));
            }
        }

        CatLink Link(CatId other) => colony.Cats.TryGetValue(other, out var o)
            ? new CatLink(other, $"{o.Name} (#{other}, {Formatting.StatusShort(o.Whereabouts.Status)})", true)
            : new CatLink(other, $"#{other} (no record in save)", false);

        if (!cat.ParentageKnown)
        {
            Parents.Add(new CatLink(default, "Parentage not recorded in the save", false));
        }
        else if (cat.Parents.Count == 0)
        {
            Parents.Add(new CatLink(default, "Founder (no parents)", false));
        }

        foreach (var p in cat.Parents)
        {
            Parents.Add(Link(p));
        }

        foreach (var c in cat.Children.Distinct().Order())
        {
            Children.Add(Link(c));
        }

        foreach (var s in colony.Graph.SiblingsOf(catId).Order())
        {
            Siblings.Add(Link(s));
        }

        if (r.Personality.Lover is { } lover)
        {
            Relationships.Add(new("Lover", $"{Link(lover).Label}, affinity {Inv(r.Personality.LoverAffinity, "0.00")}", Portraits.UiIcons.Heart));
        }

        if (r.Personality.Rival is { } rival)
        {
            Relationships.Add(new("Rival", $"{Link(rival).Label}, affinity {Inv(r.Personality.RivalAffinity, "0.00")}", Portraits.UiIcons.Rival));
        }

        IdleAnimation = catalog.Classes.FirstOrDefault(c => c.Id == r.Collar)?.IdleAnimation;
        LiveAppearance = cat.Whereabouts.Status is CatStatus.Dead ? null : CatManager.WPF.Portraits.CatColours.Of(r);
        NextQuote();
        LoadMetadata(catId);
        _ = LoadPictureAsync(catId, cat);
    }

    private async Task LoadPictureAsync(CatId id, CatOverview cat)
    {
        Picture = null;
        PictureStatus = "Drawing…";
        var image = await _portraits.GetAsync(cat, wholeBody: true);
        if (CurrentId != id)
        {
            return;
        }

        Picture = image;
        PictureStatus = image is not null ? "" : _portraits.UnavailableReason ?? "This cat could not be drawn.";
    }

    private void LoadMetadata(CatId? id)
    {
        _loadingMetadata = true;
        var m = id is { } i ? _colony.MetadataOf(i) : null;
        Note = m?.Note ?? "";
        TagsText = m is null ? "" : string.Join(", ", m.Tags);
        IsFavorite = m?.IsFavorite ?? false;
        _loadedNotes = new CatNotes(Note, m?.Tags ?? [], IsFavorite);
        MetadataDirty = false;
        _loadingMetadata = false;
    }

    /// <summary>The notes as they were when shown, to tell the user's typing from a change made elsewhere.</summary>
    private CatNotes _loadedNotes = CatNotes.Empty;
    private bool _savingMetadata;

    private List<string> TypedTags => [.. TagsText.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>The notes shown were changed elsewhere (the registry, a phone): show them, and keep what is being typed here.</summary>
    private void OnMetadataChanged(CatId id)
    {
        if (_savingMetadata || id != CurrentId)
        {
            return;
        }

        if (!MetadataDirty)
        {
            LoadMetadata(id);
            return;
        }

        var common = _loadedNotes;
        var typed = new CatNotes(Note, TypedTags, IsFavorite);
        LoadMetadata(id);
        var merged = NotesMerge.Merge(common, typed, _loadedNotes);
        _loadingMetadata = true;
        Note = merged.Note;
        TagsText = string.Join(", ", merged.Tags);
        _loadingMetadata = false;
        MetadataDirty = true;
    }

    partial void OnNoteChanged(string value) => MarkDirty();
    partial void OnTagsTextChanged(string value) => MarkDirty();

    partial void OnIsFavoriteChanged(bool value)
    {
        if (!_loadingMetadata)
        {
            _ = SaveMetadata();
        }
    }

    private void MarkDirty()
    {
        if (!_loadingMetadata)
        {
            MetadataDirty = true;
        }
    }

    [RelayCommand]
    private async Task SaveMetadata()
    {
        if (CurrentId is not { } id || !HasCat)
        {
            return;
        }

        var saved = new CatNotes(Note, TypedTags, IsFavorite);
        _savingMetadata = true;
        try
        {
            await _colony.UpdateMetadataAsync(_colony.MetadataOf(id) with { Note = saved.Note, Tags = saved.Tags, IsFavorite = saved.Favorite });
        }
        finally
        {
            _savingMetadata = false;
        }

        if (CurrentId == id)
        {
            _loadedNotes = saved;
            MetadataDirty = false;
        }
    }

    [RelayCommand]
    private void ShowTree()
    {
        if (CurrentId is { } id && HasCat)
        {
            ShowTreeRequested?.Invoke(this, id);
        }
    }

    [RelayCommand]
    private void Navigate(CatLink? link)
    {
        if (link is { HasRecord: true })
        {
            NavigateRequested?.Invoke(this, link.Id);
        }
    }
}
