using System.Collections.Concurrent;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using SkiaSharp;

namespace CatManager.Skia;

/// <summary>What was tapped: a cat's card, or the button on it that shows and hides its parents or kittens.</summary>
public sealed record TreeHit(LayoutNode Node, bool Toggle);

/// <summary>
/// The family tree as the phone shows it: the desktop's layout (<see cref="GenealogyLayouts"/>) with cards made for a small
/// screen. Immutable, so one thread may draw while another prepares the next.
/// </summary>
public sealed class FamilyTreeScene
{
    public const float CardWidth = 108, CardHeight = 130;
    private const float FaceSize = 78, ToggleRadius = 13;
    private static readonly TreeLayoutOptions Options = new() { NodeWidth = CardWidth, NodeHeight = CardHeight, HorizontalGap = 14, VerticalGap = 58, Margin = 30 };
    private static readonly SKColor Card = new(0x2B, 0x30, 0x3A), Text = new(0xF1, 0xF1, 0xF1), Muted = new(0xA9, 0xB1, 0xBD), Line = new(0x6B, 0x74, 0x84),
        Focus = new(0xF2, 0xB8, 0x4B), Up = new(0x6F, 0xB1, 0xF2), Down = new(0x7B, 0xD0, 0x88), Plain = new(0x55, 0x5E, 0x6D);

    private readonly ColonyModel _colony;
    private readonly GenealogyLayout _layout;
    private readonly Dictionary<int, LayoutNode> _byKey;
    private readonly IReadOnlySet<CatId> _ancestors, _descendants;

    private FamilyTreeScene(ColonyModel colony, GenealogyLayout layout, CatId? selected, bool whole)
    {
        _colony = colony;
        _layout = layout;
        _byKey = layout.Nodes.ToDictionary(n => n.Key);
        Selected = selected;
        IsWholeColony = whole;
        _ancestors = selected is { } a ? colony.Graph.AncestorsOf(a) : new HashSet<CatId>();
        _descendants = selected is { } d ? colony.Graph.DescendantsOf(d) : new HashSet<CatId>();
    }

    public CatId? Selected { get; }
    public bool IsWholeColony { get; }
    public SKSize Size => new((float)_layout.Width, (float)_layout.Height);
    public IReadOnlyList<LayoutNode> Nodes => _layout.Nodes;

    /// <summary>Ancestors above the cat, descendants below, siblings beside.</summary>
    /// <param name="toggledUp">Cats whose parents are shown or hidden against the default depth.</param>
    /// <param name="toggledDown">Same for kittens.</param>
    public static FamilyTreeScene Individual(ColonyModel colony, CatId focus, IReadOnlySet<CatId> toggledUp, IReadOnlySet<CatId> toggledDown)
    {
        ArgumentNullException.ThrowIfNull(colony);
        return new(colony, GenealogyLayouts.Individual(colony.Graph, focus, Options with { ToggledAncestors = toggledUp, ToggledDescendants = toggledDown }), focus, false);
    }

    /// <summary>Every cat by generation; <paramref name="selected"/> lights up its family.</summary>
    public static FamilyTreeScene Whole(ColonyModel colony, CatId? selected)
    {
        ArgumentNullException.ThrowIfNull(colony);
        return new(colony, GenealogyLayouts.Colony(colony.Graph, colony.Cats.Keys, Options), selected, true);
    }

    /// <summary>The same drawing with another cat's family lit up.</summary>
    public FamilyTreeScene Select(CatId? cat) => new(_colony, _layout, cat, IsWholeColony);

    /// <summary>The first card of a cat; null when it has none.</summary>
    public LayoutNode? CardOf(CatId cat) => _layout.Nodes.FirstOrDefault(n => n.Cat == cat && n.Role == TreeNodeRole.Focus) ?? _layout.Nodes.FirstOrDefault(n => n.Cat == cat);

    public static SKPoint CentreOf(LayoutNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new((float)node.X + (CardWidth / 2), (float)node.Y + (CardHeight / 2));
    }

    public TreeHit? Hit(SKPoint at)
    {
        // The buttons lie on the edges of the cards and are small, so they get room around them and go first.
        foreach (var n in _layout.Nodes)
        {
            if (ToggleAt(n) is { } t && SKPoint.Distance(t, at) <= ToggleRadius * 1.8f)
            {
                return new(n, true);
            }
        }

        return _layout.Nodes.FirstOrDefault(n => BoxOf(n).Contains(at)) is { } hit ? new(hit, false) : null;
    }

    private static SKRect BoxOf(LayoutNode n) => SKRect.Create((float)n.X, (float)n.Y, CardWidth, CardHeight);

    private static SKPoint? ToggleAt(LayoutNode n) => (n.CanToggle, n.Role) switch
    {
        (true, TreeNodeRole.Ancestor) => new((float)n.X + (CardWidth / 2), (float)n.Y),
        (true, TreeNodeRole.Descendant) => new((float)n.X + (CardWidth / 2), (float)n.Y + CardHeight),
        _ => null,
    };

    /// <summary>1 for the selected cat, 2 for its ancestors, 3 for its descendants, 0 for the rest.</summary>
    private int Kind(LayoutNode n) => n.Cat == Selected ? 1
        : !IsWholeColony && n.Role == TreeNodeRole.Sibling ? 0
        : _ancestors.Contains(n.Cat) ? 2 : _descendants.Contains(n.Cat) ? 3 : 0;

    private static SKColor Colour(int kind, SKColor other) => kind switch { 1 => Focus, 2 => Up, 3 => Down, _ => other };

    /// <param name="visible">The part of the drawing on the screen; the rest is skipped.</param>
    public void Draw(SKCanvas canvas, SKRect visible, IReadOnlyDictionary<CatId, SKImage> faces)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(faces);
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2, StrokeJoin = SKStrokeJoin.Round };

        // Lit lines go on top of the others.
        foreach (var lit in new[] { false, true })
        {
            foreach (var e in _layout.Edges)
            {
                var (parent, child) = (_byKey[e.ParentKey], _byKey[e.ChildKey]);
                var kind = Lit(parent, child);
                if (kind != 0 != lit)
                {
                    continue;
                }

                line.Color = Colour(kind, Line).WithAlpha((byte)(lit || !Dims ? 255 : 90));
                line.StrokeWidth = lit ? 3 : 2;
                Edge(canvas, parent, child, visible, line);
            }
        }

        using var name = new SKFont(SKTypeface.Default, 13);
        using var small = new SKFont(SKTypeface.Default, 11);
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var n in _layout.Nodes)
        {
            var box = BoxOf(n);
            if (box.IntersectsWith(SKRect.Inflate(visible, ToggleRadius, ToggleRadius)))
            {
                DrawCard(canvas, n, box, faces, name, small, paint);
            }
        }
    }

    /// <summary>In the whole colony, choosing a cat dims everyone outside its family.</summary>
    private bool Dims => IsWholeColony && Selected is not null;

    private int Lit(LayoutNode parent, LayoutNode child)
    {
        var (p, c) = (Kind(parent), Kind(child));
        return p == 2 && c is (1 or 2) ? 2 : c == 3 && p is (1 or 3) ? 3 : 0;
    }

    private static void Edge(SKCanvas canvas, LayoutNode parent, LayoutNode child, SKRect visible, SKPaint paint)
    {
        var from = new SKPoint((float)parent.X + (CardWidth / 2), (float)parent.Y + CardHeight);
        var to = new SKPoint((float)child.X + (CardWidth / 2), (float)child.Y);
        if (!SKRect.Inflate(new SKRect(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y)), 3, 3).IntersectsWith(visible))
        {
            return;
        }

        var bend = Math.Max(20, (to.Y - from.Y) / 2);
        using var path = new SKPath();
        path.MoveTo(from);
        path.CubicTo(from.X, from.Y + bend, to.X, to.Y - bend, to.X, to.Y);
        canvas.DrawPath(path, paint);
    }

    private void DrawCard(SKCanvas canvas, LayoutNode n, SKRect box, IReadOnlyDictionary<CatId, SKImage> faces, SKFont name, SKFont small, SKPaint paint)
    {
        var cat = _colony.Cats.GetValueOrDefault(n.Cat);
        var kind = Kind(n);
        var alpha = (byte)(Dims && kind == 0 ? 80 : 255);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = Card.WithAlpha(alpha);
        canvas.DrawRoundRect(box, 10, 10, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = kind == 1 ? 4 : 2;
        paint.Color = Colour(kind, Plain).WithAlpha(alpha);

        // The same cat on more than one card, reached by more than one line, has a dashed frame.
        using var dash = n.IsRepeat ? SKPathEffect.CreateDash([7, 5], 0) : null;
        paint.PathEffect = dash;
        canvas.DrawRoundRect(box, 10, 10, paint);
        paint.PathEffect = null;
        paint.Style = SKPaintStyle.Fill;

        var here = cat is not null && CatList.IsHere(cat);
        if (faces.TryGetValue(n.Cat, out var face))
        {
            paint.Color = SKColors.White.WithAlpha((byte)(here ? alpha : alpha * 45 / 100));
            canvas.DrawImage(face, SKRect.Create(box.MidX - (FaceSize / 2), box.Top + 7, FaceSize, FaceSize), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        }

        paint.Color = Text.WithAlpha(alpha);
        Line1(canvas, cat?.Name ?? $"#{n.Cat}", box, box.Top + 97, name, paint);
        paint.Color = Muted.WithAlpha(alpha);
        Line1(canvas, cat is null ? "no record" : Formatting.StatusShort(cat.Whereabouts.Status), box, box.Top + 111, small, paint);

        if (ToggleAt(n) is { } at)
        {
            paint.Color = Colour(kind, Plain);
            canvas.DrawCircle(at, ToggleRadius, paint);
            paint.Color = Card;
            canvas.DrawRect(at.X - 7, at.Y - 1.5f, 14, 3, paint);
            if (!n.IsOpen)
            {
                canvas.DrawRect(at.X - 1.5f, at.Y - 7, 3, 14, paint);
            }
        }
    }

    private static readonly ConcurrentDictionary<int, SKTypeface> Fallbacks = new();

    /// <summary>One centred line, cut to the card, in a font that has the name's letters.</summary>
    private static void Line1(SKCanvas canvas, string text, SKRect box, float baseline, SKFont font, SKPaint paint)
    {
        SKFont? other = null;
        if (!font.ContainsGlyphs(text))
        {
            var rune = text.EnumerateRunes().First(r => !font.ContainsGlyphs(r.ToString())).Value;
            other = new SKFont(Fallbacks.GetOrAdd(rune, r => SKFontManager.Default.MatchCharacter(r) ?? SKTypeface.Default), font.Size);
        }

        var f = other ?? font;
        var room = box.Width - 10;
        if (f.MeasureText(text) > room)
        {
            while (text.Length > 1 && f.MeasureText(text + "…") > room)
            {
                text = text[..^(char.IsLowSurrogate(text[^1]) ? 2 : 1)];
            }

            text = text.TrimEnd() + "…";
        }

        canvas.DrawText(text, box.MidX, baseline, SKTextAlign.Center, f, paint);
        other?.Dispose();
    }
}
