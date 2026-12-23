using System.Buffers.Binary;
using System.IO.Compression;
using CatManager.GameData;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

public class CatArtTests
{
    private static readonly (int, int)[] Triangle = [(0, 0), (200, 0), (0, 200)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Swf_reads_symbols_shapes_and_sprites(bool compressed)
    {
        var swf = SwfDocument.Load(new SwfBuilder()
            .Shape(1, (10, 20, 30, 255), Triangle)
            .Sprite(2, [(1, 1, "part", 100, -50)], [(1, 1, null, 0, 0), (2, 1, "other", 5, 5)])
            .Symbols((2, "Thing"))
            .Build(compressed));

        Assert.Equal(2, swf.Symbols["Thing"]);
        Assert.Equal(SwfCharacterKind.Shape, swf.KindOf(1));
        Assert.Equal(SwfCharacterKind.Sprite, swf.KindOf(2));
        Assert.Equal(SwfCharacterKind.None, swf.KindOf(99));

        var shape = swf.Shape(1);
        var fill = Assert.Single(shape.Fills);
        Assert.Equal(new SwfColor(10, 20, 30, 255), Assert.IsType<SwfSolidFill>(fill.Fill).Color);
        Assert.Equal(3, fill.Segments.Count);
        Assert.Equal(fill.Segments[0].Start, fill.Segments[^1].End); // closed loop
        Assert.Empty(shape.Strokes);

        Assert.Equal(2, swf.FrameCount(2));
        var f0 = Assert.Single(swf.DisplayList(2, 0));
        Assert.Equal("part", f0.Name);
        Assert.Equal(1, f0.CharacterId);
        Assert.Equal(100, f0.Matrix.Tx);
        Assert.Equal(-50, f0.Matrix.Ty);
        var f1 = swf.DisplayList(2, 1);
        Assert.Equal([1, 2], f1.Select(p => p.Depth));
        Assert.Equal("other", f1[1].Name);
    }

    [Fact]
    public void Swf_rejects_unknown_container()
    {
        Assert.Throws<InvalidDataException>(() => SwfDocument.Load("ZWS\x0a\0\0\0\0\0\0"u8.ToArray()));
    }

    [Fact]
    public void Matrix_and_colour_transform_compose_in_order()
    {
        var scale = new SwfMatrix(2, 0, 0, 2, 0, 0);
        var move = new SwfMatrix(1, 0, 0, 1, 10, 0);
        var m = SwfMatrix.Multiply(move, scale); // scale first, then move
        Assert.Equal(new SwfMatrix(2, 0, 0, 2, 10, 0), m);

        var half = new SwfColorTransform(0.5, 0.5, 0.5, 1, 0, 0, 0, 0);
        var plus = new SwfColorTransform(1, 1, 1, 1, 100, 0, 0, 0);
        var c = SwfColorTransform.Compose(plus, half).Apply(new SwfColor(200, 200, 200, 255));
        Assert.Equal(new SwfColor(200, 100, 100, 255), c);
    }

    [Fact]
    public void Palette_png_rows_are_read_with_filters()
    {
        // 16 × 2 RGB image: row 0 a ramp (filter Sub), row 1 constant (filter Up on a zero delta).
        var raw = new List<byte>();
        raw.Add(1);
        for (var x = 0; x < 16; x++)
        {
            raw.AddRange(x == 0 ? new byte[] { 0, 0, 0 } : new byte[] { 16, 1, 2 });
        }

        raw.Add(2);
        raw.AddRange(new byte[16 * 3]);
        var png = Png(16, 2, 2, [.. raw]);
        var rows = PalettePng.ReadRows(png);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new SwfColor(240, 15, 30, 255), rows[0][15]);
        Assert.Equal(rows[0], rows[1]);
    }

    [Fact]
    public void Palette_shader_maps_greys_and_keeps_colours()
    {
        var row = Enumerable.Range(0, 16).Select(i => new SwfColor((byte)i, 100, 200, 255)).ToList();
        Assert.Equal(new SwfColor(15, 100, 200, 128), CatArtComposer.ResolvePalette(new SwfColor(255, 255, 255, 128), row));
        Assert.Equal(new SwfColor(8, 100, 200, 255), CatArtComposer.ResolvePalette(new SwfColor(136, 137, 136, 255), row));
        var red = new SwfColor(200, 10, 10, 255);
        Assert.Equal(red, CatArtComposer.ResolvePalette(red, row));
    }

    /// <summary>
    /// A miniature catparts.swf: CatHeadPlacements (2 head frames) with markers "lear" and "mouth";
    /// CatEar has 2 frames (shapes 10 and 11), CatMouth one (shape 12).
    /// </summary>
    private static CatArtComposer MiniComposer()
    {
        var parts = SwfDocument.Load(new SwfBuilder()
            .Shape(1, (128, 128, 128, 255), Triangle)
            .Shape(10, (255, 0, 0, 255), Triangle)
            .Shape(11, (0, 255, 0, 255), Triangle)
            .Shape(12, (0, 0, 255, 255), Triangle)
            .Sprite(20, [(1, 10, null, 0, 0)], [(1, 11, null, 0, 0)])
            .Sprite(21, [(1, 12, null, 0, 0)])
            .Sprite(30, [(1, 1, null, 0, 0), (2, 20, "lear", -300, -300), (3, 21, "mouth", 0, 300)], [(1, 1, null, 0, 0)])
            .Symbols((30, CatArtComposer.Placements), (20, "CatEar"), (21, "CatMouth"))
            .Build(false));
        var palette = new[] { Enumerable.Range(0, 16).Select(i => new SwfColor((byte)(i * 10), 0, 0, 255)).ToList() };
        return new CatArtComposer(parts, null, palette);
    }

    private static CatLook Look(int head = 1, int ear = 1, int mouth = 1) =>
        new(head, ear, ear, 1, 1, 0, 0, mouth, 1, 1, 1, 1, 1, 1, 1, 0);

    private static List<ArtShape> Shapes(ArtNode n) => n switch
    {
        ArtShape s => [s],
        ArtGroup g => g.Children.SelectMany(Shapes).ToList(),
        ArtClip c => c.Children.SelectMany(Shapes).ToList(),
        _ => [],
    };

    [Fact]
    public void Face_puts_the_cats_own_parts_on_the_head_markers()
    {
        var c = MiniComposer();
        Assert.False(c.CanDrawBody);
        var pic = c.Face(Look(ear: 2))!;
        var ids = Shapes(pic.Root).Select(s => s.Shape.Id).ToList();
        Assert.Equal([11, 1, 12], ids); // the ear lies behind the head, the mouth on it
        Assert.All(Shapes(pic.Root), s => Assert.True(s.Paletted));
        Assert.Equal(16, pic.Palette.Count);
    }

    [Fact]
    public void Missing_or_out_of_range_parts_are_not_drawn()
    {
        var c = MiniComposer();
        Assert.Equal([1, 12], Shapes(c.Face(Look(ear: 0))!.Root).Select(s => s.Shape.Id));
        Assert.Equal([1, 12], Shapes(c.Face(Look(ear: 3))!.Root).Select(s => s.Shape.Id));
        Assert.Equal([10, 1], Shapes(c.Face(Look(mouth: -2))!.Root).Select(s => s.Shape.Id));
    }

    [Fact]
    public void Head_frame_follows_the_head_index_and_body_needs_family_tree_art()
    {
        var c = MiniComposer();
        Assert.Equal([1], Shapes(c.Face(Look(head: 2))!.Root).Select(s => s.Shape.Id));
        Assert.Null(c.Body(Look()));
    }

    /// <summary>Where the first drawing of a shape puts its own origin.</summary>
    private static SwfMatrix? Place(ArtNode n, int shape, SwfMatrix at) => n switch
    {
        ArtShape s => s.Shape.Id == shape ? at : null,
        ArtGroup g => g.Children.Select(c => Place(c, shape, SwfMatrix.Multiply(at, g.Matrix))).FirstOrDefault(m => m is not null),
        ArtClip c => c.Children.Select(x => Place(x, shape, at)).FirstOrDefault(m => m is not null),
        _ => null,
    };

    [Fact]
    public void Face_expressions_are_read_from_the_games_data()
    {
        var faces = FaceExpression.Read(GonParser.Parse("""
            faces {
                default { eyebrow_up 15 eyebrow_rotation 0 mouth closed eyes open face_offset [10 0] }
                shock { eyebrow_up 25 mouth open }
                wink { eyes [closed open] eyebrow_up [15 25] face_offset [-10, 5] }
                hardblink { eyebrow_up 0 eyes closed eyebrow_rotation 22.5 }
            }
            """));
        Assert.Equal(FaceExpression.Default, faces["default"]);
        Assert.Equal(FaceExpression.Default with { BrowUp = (25, 25), Face = CatFace.MouthOpen }, faces["shock"]);
        Assert.Equal(new FaceExpression(-10, 5, (15, 25), (0, 0), CatFace.Normal), faces["wink"]);
        Assert.Equal(new FaceExpression(10, 0, (0, 0), (22.5, 22.5), CatFace.EyesClosed), faces["hardblink"]);
        Assert.Empty(FaceExpression.Read(GonParser.Parse("num_eyes 250")));
    }

    [Fact]
    public void Eyebrows_sit_above_the_eyes_and_the_face_and_fur_turn_to_the_side()
    {
        var parts = SwfDocument.Load(new SwfBuilder()
            .Shape(1, (128, 128, 128, 255), Triangle)
            .Shape(2, (128, 128, 128, 255), Triangle)
            .Shape(10, (0, 0, 0, 255), Triangle)
            .Shape(11, (0, 0, 0, 255), Triangle)
            .Shape(12, (0, 0, 0, 255), Triangle)
            .Sprite(19, [(1, 2, null, 0, 0)])
            .Sprite(20, [(1, 10, null, 0, 0)])
            .Sprite(21, [(1, 11, null, 0, 0)])
            .Sprite(22, [(1, 12, null, 0, 0)])
            .Sprite(30, [(1, 1, null, 0, 0), (2, 19, "tex", 0, 0), (3, 20, "leye", -500, 40), (4, 22, "mouth", 0, 300)])
            .Symbols((30, CatArtComposer.Placements), (20, "CatEye"), (21, "CatEyebrow"), (22, "CatMouth"))
            .Build(false));
        var root = new CatArtComposer(parts, null, []).Face(Look() with { LeftEyebrow = 1 })!.Root;
        (double, double) At(int shape) => Place(root, shape, SwfMatrix.Identity) is { } m ? (m.Tx, m.Ty) : throw new InvalidOperationException();

        Assert.Equal((0, 0), At(1)); // the head itself stays
        Assert.Equal((200, 0), At(2)); // face_offset [10 0], 20 twips to the pixel
        Assert.Equal((-300, 40), At(10));
        Assert.Equal((-300, 40 - 300), At(11)); // eyebrow_up 15
        Assert.Equal((200, 300), At(12));
    }

    [GameInstalledFact]
    public async Task Every_cat_in_the_real_save_can_be_drawn_from_the_installed_game()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));
        Assert.True(composer.CanDrawBody);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        foreach (var cat in snapshot.Cats.Values)
        {
            var look = CatLook.From(cat.Appearance);
            var body = composer.Body(look);
            Assert.NotNull(body);
            Assert.True(Shapes(body.Root).Count > Shapes(composer.Face(look)!.Root).Count, $"cat {cat.Id}: body should add parts to the face");
        }
    }

    private static byte[] Png(int w, int h, byte colorType, byte[] filteredRows)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)h);
        ihdr[8] = 8;
        ihdr[9] = colorType;
        Chunk(ms, "IHDR", ihdr);
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true))
            {
                zs.Write(filteredRows);
            }

            Chunk(ms, "IDAT", z.ToArray());
        }

        Chunk(ms, "IEND", []);
        return ms.ToArray();

        static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
            s.Write(len);
            s.Write(System.Text.Encoding.ASCII.GetBytes(type));
            s.Write(data);
            s.Write(new byte[4]); // CRC is not checked by the reader
        }
    }
}
