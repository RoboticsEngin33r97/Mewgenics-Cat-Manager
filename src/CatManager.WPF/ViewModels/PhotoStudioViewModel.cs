using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.GameData.CatArt;
using CatManager.WPF.Portraits;
using CatManager.WPF.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CatManager.WPF.ViewModels;

public sealed record PhotoCatChoice(CatId Id, string Label)
{
    public override string ToString() => Label;
}

public sealed record FaceChoice(CatFace Face, string Name);

public sealed record SizeChoice(double CatHeight, string Name);

/// <summary>A cat that can be in the group photo (it has been on an expedition, or any cat when all are shown).</summary>
public sealed partial class PhotoCandidate(CatId id, string label, string reason, bool inParty) : ObservableObject
{
    public CatId Id { get; } = id;
    public string Label { get; } = label;
    public string Reason { get; } = reason;
    public bool InParty { get; } = inParty;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A cat in the photo and how it poses.</summary>
public sealed partial class PhotoSubject(CatId id, string name, CatAppearance appearance, string? classIdle) : ObservableObject
{
    public CatId Id { get; } = id;
    public string Name { get; } = name;
    public CatAppearance Appearance { get; } = appearance;
    public string? ClassIdle { get; } = classIdle;

    [ObservableProperty] public partial PhotoPose? Pose { get; set; }

    /// <summary>Moment of the pose's animation, 0–100 %.</summary>
    [ObservableProperty] public partial double Moment { get; set; }

    [ObservableProperty] public partial FaceChoice? Face { get; set; }
    [ObservableProperty] public partial bool Mirror { get; set; }

    partial void OnPoseChanged(PhotoPose? value)
    {
        if (value is not null)
        {
            Moment = Math.Round(value.Moment * 100);
        }
    }
}

/// <summary>
/// Photo Studio: a portrait of one cat or a group photo of cats that have been on an expedition, each in a pose of the
/// game's animations; saved as PNG. The cats are drawn from the game's art in memory.
/// </summary>
public sealed partial class PhotoStudioViewModel : ObservableObject
{
    public const int MaxGroup = 8;

    private readonly ColonyService _colony;
    private readonly PortraitService _portraits;
    private readonly CatPhotoService _photos;
    private readonly DialogService _dialogs;
    private readonly DispatcherTimer _refresh;
    private readonly Random _rng = new();
    private CatArtComposer? _composer;
    private bool _suspend;
    private int _generation;

    public PhotoStudioViewModel(ColonyService colony, PortraitService portraits, CatPhotoService photos, DialogService dialogs)
    {
        _colony = colony;
        _portraits = portraits;
        _photos = photos;
        _dialogs = dialogs;
        _refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _refresh.Tick += async (_, _) =>
        {
            _refresh.Stop();
            await RenderPreviewAsync();
        };
        Faces = [new(CatFace.Normal, "Normal"), new(CatFace.EyesClosed, "Eyes closed"), new(CatFace.MouthOpen, "Meowing"), new(CatFace.EyesClosed | CatFace.MouthOpen, "Yawning")];
        Sizes = [new(512, "Small (cats 512 px)"), new(1024, "Large (cats 1024 px)"), new(2048, "Huge (cats 2048 px)")];
        ExportSize = Sizes[1];
        GifSizes = [new(200, "Small (cats 200 px)"), new(320, "Medium (cats 320 px)"), new(480, "Large (cats 480 px)")];
        GifSize = GifSizes[1];
        Background = PhotoBackground.Studio;
        _colony.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ColonyService.Colony))
            {
                Reload();
            }
        };
        Reload();
    }

    public ObservableCollection<PhotoCatChoice> AllCats { get; } = [];
    public ObservableCollection<PhotoCandidate> Candidates { get; } = [];
    public ObservableCollection<PhotoSubject> Subjects { get; } = [];
    public ObservableCollection<PhotoPose> Poses { get; } = [];
    public IReadOnlyList<FaceChoice> Faces { get; }
    public IReadOnlyList<SizeChoice> Sizes { get; }

    /// <summary>Sizes offered for an animated GIF: smaller than photos, since every frame is a whole picture.</summary>
    public IReadOnlyList<SizeChoice> GifSizes { get; }
    public IReadOnlyList<PhotoBackground> Backgrounds { get; } = Enum.GetValues<PhotoBackground>();

    /// <summary>True: group photo; false: portrait of one cat.</summary>
    [ObservableProperty] public partial bool IsGroup { get; set; }

    [ObservableProperty] public partial PhotoCatChoice? PortraitCat { get; set; }
    [ObservableProperty] public partial bool ShowAllCats { get; set; }
    [ObservableProperty] public partial PhotoBackground Background { get; set; }
    [ObservableProperty] public partial bool ShowNames { get; set; } = true;
    [ObservableProperty] public partial string Caption { get; set; } = "";
    [ObservableProperty] public partial SizeChoice ExportSize { get; set; }
    [ObservableProperty] public partial SizeChoice GifSize { get; set; }

    /// <summary>Show the animation live in the preview instead of the still photo: the frames the GIF is written from.</summary>
    [ObservableProperty] public partial bool PreviewGif { get; set; }

    /// <summary>The animation the preview plays when <see cref="PreviewGif"/> is on.</summary>
    [ObservableProperty] public partial PhotoAnimation? AnimatedPreview { get; private set; }

    /// <summary>True while a GIF is being made (the button is disabled).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveGifCommand))] public partial bool IsMakingGif { get; private set; }
    [ObservableProperty] public partial PhotoPose? PoseForAll { get; set; }
    [ObservableProperty] public partial ImageSource? Preview { get; private set; }
    [ObservableProperty] public partial string Message { get; private set; } = "";
    [ObservableProperty] public partial string GroupInfo { get; private set; } = "";

    public bool IsPortrait => !IsGroup;

    /// <summary>Opens the studio on a portrait of this cat.</summary>
    public void ShowPortrait(CatId id)
    {
        IsGroup = false;
        PortraitCat = AllCats.FirstOrDefault(c => c.Id == id) ?? PortraitCat;
    }

    private void Reload()
    {
        _suspend = true;
        AllCats.Clear();
        Candidates.Clear();
        Subjects.Clear();
        var colony = _colony.Colony;
        if (colony is not null)
        {
            foreach (var c in colony.Cats.Values.OrderBy(c => c.Record.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                AllCats.Add(new PhotoCatChoice(c.Record.Id, $"{c.Record.Name} (#{c.Record.Id}, {Formatting.StatusShort(c.Whereabouts.Status)})"));
            }

            FillCandidates(colony);
        }

        PortraitCat = AllCats.FirstOrDefault();
        _suspend = false;
        _ = LoadPosesAsync();
    }

    private void FillCandidates(ColonyModel colony)
    {
        foreach (var c in Candidates)
        {
            c.PropertyChanged -= OnCandidateChanged;
        }

        var selected = Candidates.Where(c => c.IsSelected).Select(c => c.Id).ToHashSet();
        Candidates.Clear();
        var party = Expeditions.CurrentParty(colony).ToHashSet();
        var cats = ShowAllCats
            ? [.. colony.Cats.Values.OrderBy(c => party.Contains(c.Record.Id) ? 0 : 1).ThenBy(c => c.Record.Name, StringComparer.CurrentCultureIgnoreCase)]
            : Expeditions.Adventurers(colony);
        foreach (var c in cats)
        {
            var candidate = new PhotoCandidate(c.Record.Id, $"{c.Record.Name} (#{c.Record.Id})", Expeditions.Reason(c), party.Contains(c.Record.Id))
            {
                IsSelected = selected.Contains(c.Record.Id),
            };
            candidate.PropertyChanged += OnCandidateChanged;
            Candidates.Add(candidate);
        }

        var adventurers = Expeditions.Adventurers(colony).Count;
        GroupInfo = $"{adventurers} cats have been on an expedition (out now, back and retired, or fallen in battle). "
                    + (party.Count > 0 ? $"The current party has {party.Count}. " : "No party is out now. ")
                    + "The save does not record earlier parties.";
    }

    private async Task LoadPosesAsync()
    {
        _composer = await _portraits.ComposerAsync();
        Poses.Clear();
        if (_composer is { CanAnimate: true } composer)
        {
            foreach (var p in PhotoPoses.Available(l => composer.Animation(l)?.Frames))
            {
                Poses.Add(p);
            }
        }

        Message = Poses.Count == 0 ? _portraits.UnavailableReason ?? "The game's cat animations are not available." : "";
        PoseForAll = Poses.FirstOrDefault(p => p.Name == "Proud") ?? Poses.FirstOrDefault();
        RebuildSubjects();
    }

    partial void OnIsGroupChanged(bool value)
    {
        OnPropertyChanged(nameof(IsPortrait));
        RebuildSubjects();
    }

    partial void OnPortraitCatChanged(PhotoCatChoice? value) => RebuildSubjects();

    partial void OnShowAllCatsChanged(bool value)
    {
        if (_colony.Colony is { } colony)
        {
            FillCandidates(colony);
        }
    }

    partial void OnBackgroundChanged(PhotoBackground value) => QueueRefresh();

    partial void OnShowNamesChanged(bool value) => QueueRefresh();

    partial void OnCaptionChanged(string value) => QueueRefresh();

    partial void OnPreviewGifChanged(bool value) => QueueRefresh();

    partial void OnGifSizeChanged(SizeChoice value)
    {
        if (PreviewGif)
        {
            QueueRefresh();
        }
    }

    private void OnCandidateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PhotoCandidate.IsSelected) || sender is not PhotoCandidate c)
        {
            return;
        }

        if (c.IsSelected && Candidates.Count(x => x.IsSelected) > MaxGroup)
        {
            c.IsSelected = false;
            Message = $"A group photo has room for {MaxGroup} cats.";
            return;
        }

        RebuildSubjects();
    }

    /// <summary>Selects the current expedition party (or, with none out, nobody).</summary>
    [RelayCommand]
    private void UseCurrentParty()
    {
        _suspend = true;
        foreach (var c in Candidates)
        {
            c.IsSelected = c.InParty;
        }

        _suspend = false;
        RebuildSubjects();
    }

    [RelayCommand]
    private void ClearGroup()
    {
        _suspend = true;
        foreach (var c in Candidates)
        {
            c.IsSelected = false;
        }

        _suspend = false;
        RebuildSubjects();
    }

    [RelayCommand]
    private void ApplyPoseToAll()
    {
        foreach (var s in Subjects)
        {
            s.Pose = PoseForAll;
        }
    }

    [RelayCommand]
    private void RandomPoses()
    {
        if (Poses.Count == 0)
        {
            return;
        }

        foreach (var s in Subjects)
        {
            s.Pose = Poses[_rng.Next(Poses.Count)];
            s.Mirror = _rng.Next(4) == 0;
        }
    }

    private void RebuildSubjects()
    {
        if (_suspend)
        {
            return;
        }

        var colony = _colony.Colony;
        var keep = Subjects.ToDictionary(s => s.Id);
        foreach (var s in Subjects)
        {
            s.PropertyChanged -= OnSubjectChanged;
        }

        Subjects.Clear();
        if (colony is not null)
        {
            IEnumerable<CatId> ids = IsGroup
                ? Candidates.Where(c => c.IsSelected).Select(c => c.Id)
                : PortraitCat is { } p ? [p.Id] : [];
            foreach (var id in ids)
            {
                if (!colony.Cats.TryGetValue(id, out var cat))
                {
                    continue;
                }

                var subject = keep.GetValueOrDefault(id) ?? NewSubject(colony, cat);
                subject.PropertyChanged += OnSubjectChanged;
                Subjects.Add(subject);
            }
        }

        QueueRefresh();
    }

    private PhotoSubject NewSubject(ColonyModel colony, CatOverview cat)
    {
        var idle = colony.Catalog.Classes.FirstOrDefault(c => c.Id == cat.Record.Collar)?.IdleAnimation;
        // A dead cat plays dead by default: Mewgenics humour, and honest about its whereabouts.
        var pose = cat.Whereabouts.Status == CatStatus.Dead
            ? Poses.FirstOrDefault(p => p.Label == "deadF")
            : IsGroup ? PoseForAll : Poses.FirstOrDefault(p => p.Label == PhotoPoses.ClassStance);
        return new PhotoSubject(cat.Record.Id, cat.Record.Name, CatManager.WPF.Portraits.CatColours.Of(cat.Record), idle)
        {
            Pose = pose ?? Poses.FirstOrDefault(),
            Face = Faces[0],
        };
    }

    private void OnSubjectChanged(object? sender, PropertyChangedEventArgs e) => QueueRefresh();

    private void QueueRefresh()
    {
        if (_suspend)
        {
            return;
        }

        _refresh.Stop();
        _refresh.Start();
    }

    private IReadOnlyList<PhotoCat> Cats()
    {
        if (_composer is not { } composer)
        {
            return [];
        }

        return [.. Subjects.Where(s => s.Pose is not null).Select(s =>
        {
            var label = PhotoPoses.LabelFor(s.Pose!, s.ClassIdle, l => composer.Animation(l)?.Frames);
            var frames = composer.Animation(label)?.Frames ?? 1;
            return new PhotoCat(s.Name, s.Appearance, label, PhotoPoses.Frame(s.Moment / 100, frames), s.Face?.Face ?? CatFace.Normal, s.Mirror);
        })];
    }

    private PhotoOptions Options(double catHeight) =>
        new(Background, ShowNames, string.IsNullOrWhiteSpace(Caption) ? null : Caption, catHeight);

    private async Task RenderPreviewAsync()
    {
        var generation = ++_generation;
        var cats = Cats();
        ImageSource? image = null;
        PhotoAnimation? animation = null;
        if (cats.Count > 0 && PreviewGif)
        {
            Message = "Preparing the animation…";
            animation = await _photos.PrepareAnimationAsync(cats, Options(GifSize.CatHeight));
            if (generation == _generation && Message == "Preparing the animation…")
            {
                Message = animation is null ? "The animation could not be drawn." : "";
            }
        }
        else if (cats.Count > 0)
        {
            image = await _photos.RenderAsync(cats, Options(420));
        }

        if (generation == _generation)
        {
            Preview = image;
            AnimatedPreview = animation;
            if (cats.Count == 0 && Poses.Count > 0)
            {
                Message = IsGroup ? "Tick the cats for the group photo." : "Pick a cat for the portrait.";
            }
            else if (Message.StartsWith("Tick", StringComparison.Ordinal) || Message.StartsWith("Pick", StringComparison.Ordinal) || Message.StartsWith("A group", StringComparison.Ordinal))
            {
                Message = "";
            }
        }
    }

    [RelayCommand]
    private async Task Save()
    {
        var cats = Cats();
        if (cats.Count == 0)
        {
            return;
        }

        var name = IsGroup ? (string.IsNullOrWhiteSpace(Caption) ? "Expedition group photo" : Caption.Trim()) : $"{cats[0].Name} portrait";
        if (_dialogs.PickPhotoFile(name + ".png") is not { } path)
        {
            return;
        }

        var photo = await _photos.RenderAsync(cats, Options(ExportSize.CatHeight));
        if (photo is null)
        {
            Message = "The photo could not be drawn.";
            return;
        }

        try
        {
            CatPhotoService.SavePng(photo, path);
            Message = $"Saved {photo.PixelWidth} × {photo.PixelHeight} PNG to {path}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Message = "Could not save the photo: " + ex.Message;
        }
    }

    /// <summary>
    /// Saves an animated GIF of the cats playing their chosen poses from the start, looping, at the game's speed. The
    /// moment slider does not apply: the whole animation plays.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveGif))]
    private async Task SaveGif()
    {
        var cats = Cats();
        if (cats.Count == 0)
        {
            return;
        }

        var name = IsGroup ? (string.IsNullOrWhiteSpace(Caption) ? "Expedition group" : Caption.Trim()) : $"{cats[0].Name} {Subjects.FirstOrDefault(s => s.Pose is not null)?.Pose?.Name.ToLowerInvariant()}";
        if (_dialogs.PickGifFile(name.Trim() + ".gif") is not { } path)
        {
            return;
        }

        IsMakingGif = true;
        try
        {
            var progress = new Progress<double>(p => Message = $"Making the GIF… {p:P0}");
            var result = await _photos.SaveGifAsync(cats, Options(GifSize.CatHeight), path, progress);
            Message = result is { } r
                ? $"Saved {r.Width} × {r.Height} GIF, {r.Frames} frames, to {path}."
                : "The animation could not be drawn.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            Message = "Could not save the GIF: " + ex.Message;
        }
        finally
        {
            IsMakingGif = false;
        }
    }

    private bool CanSaveGif() => !IsMakingGif;

    [RelayCommand]
    private async Task Copy()
    {
        var cats = Cats();
        if (cats.Count > 0 && await _photos.RenderAsync(cats, Options(ExportSize.CatHeight)) is { } photo)
        {
            try
            {
                Clipboard.SetImage(photo);
                Message = "Photo copied to the clipboard.";
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                Message = "Could not copy the photo: " + ex.Message;
            }
        }
    }
}
