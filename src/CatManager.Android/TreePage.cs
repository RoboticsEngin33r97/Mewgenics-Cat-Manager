using System.Collections.Concurrent;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Skia;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace CatManager.Phone;

/// <summary>One cat's family, or the whole colony. Drag to move, pinch to zoom, tap a cat to follow its line.</summary>
internal sealed class TreePage : ContentPage
{
    /// <summary>What the view's drawing thread shows: replaced as a whole, never changed.</summary>
    private sealed record Drawing(FamilyTreeScene Scene, SKMatrix Matrix, IReadOnlyDictionary<CatId, SKImage> Faces);

    private readonly PhoneSession _session;
    private readonly IReadOnlyList<CatOverview> _cats;
    private readonly SKGLView _view = new() { HasRenderLoop = false, EnableTouchEvents = true };
    private readonly Label _name = Look.Label("", 16, bold: true), _about = Look.Label("", 12, Look.Muted);
    private readonly Button _open = new() { Text = "Open cat", VerticalOptions = LayoutOptions.Center };
    private readonly ToolbarItem _mode = new();
    private readonly PanZoom _pan;
    private readonly float _density = (float)DeviceDisplay.MainDisplayInfo.Density;
    private readonly HashSet<CatId> _up = [], _down = [];
    private ConcurrentDictionary<CatId, SKImage> _faces = new();
    private CatDrawings? _facesFrom;
    private volatile Drawing? _frame;
    private FamilyTreeScene? _scene;
    private CatId? _cat;
    private bool _whole, _centred;
    private int _turn;

    /// <param name="cats">The list the user came from, for the arrows of a cat's page.</param>
    /// <param name="cat">Whose family to show; null for the whole colony.</param>
    public TreePage(PhoneSession session, IReadOnlyList<CatOverview> cats, CatId? cat)
    {
        _session = session;
        _cats = cats;
        _cat = cat;
        _whole = cat is null;
        _pan = new PanZoom { TapSlop = 10 * _density };
        BackgroundColor = Look.Back;
        ToolbarItems.Add(_mode);
        ToolbarItems.Add(new ToolbarItem("Fit", null, () =>
        {
            if (_scene is { } scene)
            {
                _pan.Centre(new SKPoint(scene.Size.Width / 2, scene.Size.Height / 2), _pan.FitScale);
                Redraw();
            }
        }));
        _mode.Clicked += (_, _) =>
        {
            _whole = !_whole;
            _cat ??= _whole ? null : Deepest();
            Rebuild();
        };
        _open.Clicked += (_, _) => OpenCat();
        _view.PaintSurface += Paint;
        _view.Touch += Touched;
        _view.SizeChanged += (_, _) => Fit();

        var bar = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 10, Padding = new Thickness(16, 8), BackgroundColor = Look.Card };
        bar.Add(new VerticalStackLayout { Children = { _name, _about }, VerticalOptions = LayoutOptions.Center });
        bar.Add(_open, 1);
        var grid = new Grid { RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        grid.Add(_view);
        grid.Add(bar, 0, 1);
        Content = grid;
    }

    /// <summary>Another cat's family, for a page that goes back to this one.</summary>
    public void Follow(CatId cat)
    {
        _cat = cat;
        _whole = false;
        _scene = null;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _session.CatsChanged += Rebuild;
        if (_scene is null)
        {
            Rebuild();
        }
        else
        {
            Redraw();
        }
    }

    protected override void OnDisappearing()
    {
        _session.CatsChanged -= Rebuild;
        _pan.Cancel();
        base.OnDisappearing();
    }

    /// <summary>The cat living here with the longest recorded line, so that the first family shows something.</summary>
    private CatId? Deepest() => _session.Cats?.Colony is { } colony
        ? colony.Cats.Values.OrderByDescending(CatList.IsHere).ThenByDescending(c => colony.Graph.PedigreeDepth(c.Id) ?? 0).ThenBy(c => c.Id).FirstOrDefault()?.Id
        : null;

    private void Rebuild()
    {
        _up.Clear();
        _down.Clear();
        _ = BuildAsync(null);
    }

    /// <param name="keep">A card that stays where it is on the screen; null to go to the chosen cat.</param>
    private async Task BuildAsync(CatId? keep)
    {
        var turn = ++_turn;
        try
        {
            if (_session.Cats is not { Colony: { } colony } cats)
            {
                (_scene, _frame) = (null, null);
                _view.InvalidateSurface();
                Describe();
                return;
            }

            if (_cat is { } gone && !colony.Cats.ContainsKey(gone) && !colony.Graph.HasPedigree(gone) && colony.Graph.ChildrenOf(gone).Count == 0)
            {
                _cat = null; // not in the save any more
            }

            if (!_whole)
            {
                _cat ??= Deepest();
            }

            var (whole, cat) = (_whole, _cat);
            var (up, down) = (_up.ToHashSet(), _down.ToHashSet());
            var scene = await Task.Run(() => whole || cat is null ? FamilyTreeScene.Whole(colony, cat) : FamilyTreeScene.Individual(colony, cat.Value, up, down));
            if (turn != _turn)
            {
                return;
            }

            var held = keep is { } k && _scene?.CardOf(k) is { } before ? _pan.Matrix.MapPoint(FamilyTreeScene.CentreOf(before)) : (SKPoint?)null;
            _scene = scene;
            _centred = false;
            Describe();
            if (held is { } at && scene.CardOf(keep!.Value) is { } card)
            {
                _centred = true;
                Fit();
                _pan.Pin(FamilyTreeScene.CentreOf(card), at);
                Redraw();
            }
            else
            {
                Fit();
            }

            await LoadFacesAsync(colony, cats);
        }
        catch (Exception ex)
        {
            _session.Fail(ex);
        }
    }

    /// <summary>Tells the view its size, and the first time puts the chosen cat, or everything, in the middle.</summary>
    private void Fit()
    {
        if (_scene is not { } scene || _view.Width <= 0 || _view.Height <= 0)
        {
            return;
        }

        _pan.Resize(scene.Size, new SKSize((float)_view.Width * _density, (float)_view.Height * _density), 2 * _density);
        if (!_centred)
        {
            _centred = true;
            if (scene.Selected is { } cat && scene.CardOf(cat) is { } card)
            {
                _pan.Centre(FamilyTreeScene.CentreOf(card), Math.Clamp(_pan.FitScale, 0.55f * _density, 1.1f * _density));
            }
            else
            {
                _pan.Centre(new SKPoint(scene.Size.Width / 2, scene.Size.Height / 2), _pan.FitScale);
            }
        }

        Redraw();
    }

    /// <summary>Draws the faces not yet drawn, a few at a time so that they appear as they are ready.</summary>
    private async Task LoadFacesAsync(ColonyModel colony, PhoneCats cats)
    {
        var drawings = cats.Drawings;
        if (!ReferenceEquals(drawings, _facesFrom))
        {
            (_facesFrom, _faces) = (drawings, new());
        }

        if (drawings is null)
        {
            return;
        }

        var faces = _faces;
        foreach (var some in colony.Cats.Values.Where(c => !faces.ContainsKey(c.Id)).ToList().Chunk(12))
        {
            await Task.Run(() =>
            {
                foreach (var c in some)
                {
                    if (drawings.FaceImage(cats.LookOf(c.Record)) is { } face)
                    {
                        faces[c.Id] = face;
                    }
                }
            });
            if (!ReferenceEquals(faces, _faces))
            {
                return;
            }

            Redraw();
        }
    }

    private void Redraw()
    {
        if (_scene is { } scene)
        {
            _frame = new Drawing(scene, _pan.Matrix, _faces);
            _view.InvalidateSurface();
        }
    }

    private void Describe()
    {
        var colony = _session.Cats?.Colony;
        Title = _whole ? "The whole colony" : "Family tree";
        _mode.Text = _whole ? "Family" : "Everyone";
        var cat = _cat is { } id ? colony?.Cats.GetValueOrDefault(id) : null;
        _open.IsVisible = cat is not null;
        if (_cat is not { } chosen || colony is null)
        {
            _name.Text = colony is null ? "No cats yet" : "Tap a cat to light up its family";
            _about.Text = "";
            return;
        }

        var (parents, kittens) = (colony.Graph.ParentsOf(chosen).Count, colony.Graph.ChildrenOf(chosen).Count);
        _name.Text = cat?.Name ?? $"#{chosen} (no record left in the save)";
        _about.Text = $"{parents} known {(parents == 1 ? "parent" : "parents")}, {kittens} {(kittens == 1 ? "kitten" : "kittens")}. Blue: ancestors. Green: descendants."
            + (_scene?.Nodes.Any(n => n.IsRepeat) == true ? " Dashed: on more than one line." : "");
    }

    private void Touched(object? sender, SKTouchEventArgs e)
    {
        e.Handled = true;
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed:
                _pan.Down(e.Id, e.Location);
                break;
            case SKTouchAction.Moved:
                if (_pan.Move(e.Id, e.Location))
                {
                    Redraw();
                }

                break;
            case SKTouchAction.Released:
                if (_pan.Up(e.Id, e.Location) is { } at)
                {
                    Tap(at);
                }

                break;
            case SKTouchAction.Cancelled:
                _pan.Cancel();
                break;
        }
    }

    private void Tap(SKPoint at)
    {
        if (_scene is not { } scene)
        {
            return;
        }

        var hit = scene.Hit(at);
        if (hit is { Toggle: true, Node: var node })
        {
            var set = node.Role == TreeNodeRole.Ancestor ? _up : _down;
            if (!set.Remove(node.Cat))
            {
                set.Add(node.Cat);
            }

            _ = BuildAsync(node.Cat);
        }
        else if (hit is not null && hit.Node.Cat == _cat)
        {
            OpenCat();
        }
        else if (scene.IsWholeColony)
        {
            _cat = hit?.Node.Cat;
            _scene = scene.Select(_cat);
            Describe();
            Redraw();
        }
        else if (hit is not null)
        {
            _cat = hit.Node.Cat;
            Rebuild();
        }
    }

    /// <summary>To the cat's page: back to it when the user came from there, so that pages do not pile up.</summary>
    private async void OpenCat()
    {
        if (_cat is not { } cat || _session.Cats?.Colony?.Cats.ContainsKey(cat) != true
            || Navigation.NavigationStack is not [.., var before, var top] || top != this)
        {
            return;
        }

        if (before is CatDetailPage page)
        {
            page.Follow(cat);
            await Navigation.PopAsync();
        }
        else
        {
            await Navigation.PushAsync(new CatDetailPage(_session, _cats, cat));
        }
    }

    private void Paint(object? sender, SKPaintGLSurfaceEventArgs e)
    {
        // This runs on the view's own drawing thread, where an exception would end the app.
        try
        {
            var canvas = e.Surface.Canvas;
            canvas.Clear(Look.BackSkia);
            if (_frame is { } frame && frame.Matrix.TryInvert(out var back))
            {
                canvas.Concat(frame.Matrix);
                frame.Scene.Draw(canvas, back.MapRect(SKRect.Create(e.BackendRenderTarget.Width, e.BackendRenderTarget.Height)), frame.Faces);
            }
        }
        catch (Exception ex)
        {
            _frame = null;
            Dispatcher.Dispatch(() => _session.Fail(ex));
        }
    }
}
