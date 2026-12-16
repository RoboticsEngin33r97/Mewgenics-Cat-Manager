using System.Text;
using CatManager.Core.GameData;
using CatManager.Core.Models;
using CatManager.GameData;

namespace CatManager.Tests;

/// <summary>All game data here is invented for the tests; no real game files are used or stored.</summary>
public class GameDataTests
{
    [Fact]
    public void Gon_parses_objects_lists_strings_and_brace_comments()
    {
        var root = GonParser.Parse("""
            // file comment
            Alpha { //Rock Bod (frame 3)
                name "Two words"
                count 3, tags [a b "c d"]
                inner { x 1 }
            }
            /* block
               comment */
            Beta 5
            """);
        var alpha = Assert.IsType<GonObject>(root["Alpha"]);
        Assert.Equal("Rock Bod (frame 3)", alpha.Comment);
        Assert.Equal("Two words", alpha.Str("name"));
        Assert.Equal("3", alpha.Str("count"));
        var tags = Assert.IsType<GonList>(alpha["tags"]);
        Assert.Equal(["a", "b", "c d"], tags.Items.Cast<GonScalar>().Select(s => s.Value));
        Assert.Equal("1", alpha.Obj("inner")!.Str("x"));
        Assert.Equal("5", root.Str("Beta"));
    }

    [Fact]
    public void Gon_repeated_key_keeps_all_entries_and_indexer_returns_last()
    {
        var root = GonParser.Parse("e { tag a tag b }");
        var e = root.Obj("e")!;
        Assert.Equal(2, e.Entries.Count(x => x.Key == "tag"));
        Assert.Equal("b", e.Str("tag"));
    }

    [Fact]
    public void Gon_rejects_value_missing_at_end()
    {
        Assert.Throws<FormatException>(() => GonParser.Parse("key"));
    }

    [Fact]
    public void Csv_handles_quotes_doubled_quotes_and_newlines()
    {
        var rows = Csv.Parse("a,b\r\n\"x, y\",\"he said \"\"hi\"\"\"\n\"multi\nline\",z").ToList();
        Assert.Equal(3, rows.Count);
        Assert.Equal(["x, y", "he said \"hi\""], rows[1]);
        Assert.Equal(["multi\nline", "z"], rows[2]);
    }

    private const string Text = """
        KEY,en,notes,de
        A_NAME,Fire,,Feuer
        A_DESC,"Deal [img:int] damage to {him}, {catname}&nbsp;wins.",,
        EMPTY,,,
        """;

    [Fact]
    public void Text_table_uses_chosen_language_with_english_fallback_and_cleans_markup()
    {
        var de = GameTextTable.Parse(Text, "de");
        Assert.Equal("de", de.Language);
        Assert.Equal("Feuer", de.Get("A_NAME"));
        Assert.Equal("Deal INT damage to them, this cat wins.", de.Get("A_DESC"));
        Assert.Null(de.Get("EMPTY"));
        Assert.Null(de.Get("MISSING"));
        Assert.Equal("en", GameTextTable.Parse(Text, "xx").Language);
    }

    [Fact]
    public void Text_table_rejects_wrong_header()
    {
        Assert.Throws<InvalidDataException>(() => GameTextTable.Parse("ID,text\nx,y"));
    }

    [Fact]
    public void Gpak_reads_entries_by_name()
    {
        var path = Path.Combine(Path.GetTempPath(), $"catmanager-test-{Guid.NewGuid():N}.gpak");
        try
        {
            var entries = new (string Name, byte[] Data)[] { ("data/a.txt", "hello"u8.ToArray()), ("data/b.gon", "x 1"u8.ToArray()) };
            using (var fs = File.Create(path))
            using (var bw = new BinaryWriter(fs, Encoding.UTF8))
            {
                bw.Write((uint)entries.Length);
                foreach (var (name, data) in entries)
                {
                    var n = Encoding.UTF8.GetBytes(name);
                    bw.Write((ushort)n.Length);
                    bw.Write(n);
                    bw.Write((uint)data.Length);
                }

                foreach (var (_, data) in entries)
                {
                    bw.Write(data);
                }
            }

            var gpak = GpakArchive.Open(path);
            Assert.Equal(2, gpak.EntryNames.Count);
            Assert.Equal("hello", gpak.ReadText("data/a.txt"));
            Assert.Equal("x 1", gpak.ReadText("data/b.gon"));
            Assert.Throws<KeyNotFoundException>(() => gpak.Read("nope"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static GameCatalog Catalog()
    {
        var text = GameTextTable.Parse("""
            KEY,en
            AB_SURF_NAME,Surf
            AB_SURF_DESC,A wave.
            PS_PARA_NAME,Paranoia
            PS_PARA_DESC1,Level one text
            PS_PARA_DESC2,Level two text
            CAT_CLASS_MEDIC_NAME,Cleric
            ITEM_NAME,Pipe
            MUTATION_BODY_301_DESC,Thorny.
            MUTATION_EYES_M2_DESC,Blind.
            """);
        var gons = new (string, GonObject)[]
        {
            ("data/abilities/a.gon", GonParser.Parse("Surf { meta { name AB_SURF_NAME desc AB_SURF_DESC class Mage } } Surf2 { variant_of Surf meta { } }")),
            ("data/passives/p.gon", GonParser.Parse("Paranoia { name PS_PARA_NAME class Disorder 1 { desc PS_PARA_DESC1 } 2 { desc PS_PARA_DESC2 } }")),
            ("data/items/i.gon", GonParser.Parse("Pipe { name ITEM_NAME kind weapon }")),
            ("data/mutations/body.gon", GonParser.Parse("body { 301 { //cactus bod (spiky)\n str -1 con 2 tag common } 700 { //lumpy\n tag birth_defect cha -2 } }")),
            ("data/mutations/eyes.gon", GonParser.Parse("eyes { -2 { //no eyes\n } }")),
        };
        return GameCatalog.FromParts(text, gons);
    }

    [Fact]
    public void Catalog_resolves_abilities_including_variants()
    {
        var c = Catalog();
        Assert.Equal("Surf", c.Ability("Surf")!.Name);
        Assert.Equal("A wave.", c.Ability("Surf")!.Description);
        var v = c.Ability("Surf2")!;
        Assert.Equal("Surf+", v.Name);
        Assert.Equal("Surf", v.VariantOf);
        Assert.Null(c.Ability("Unknown"));
    }

    [Fact]
    public void Catalog_resolves_passives_disorders_items_and_classes()
    {
        var c = Catalog();
        var p = c.Passive("Paranoia")!;
        Assert.True(p.IsDisorder);
        Assert.Equal("Level two text", p.Describe(2));
        Assert.Equal("Pipe", c.Item("Pipe")!.Name);
        Assert.Equal("weapon", c.Item("Pipe")!.Slot);
        Assert.Equal("Cleric", c.ClassName("Medic"));
        Assert.Null(c.ClassName("Nope"));
    }

    [Fact]
    public void Catalog_reads_mutation_labels_kinds_and_stats()
    {
        var c = Catalog();
        var m = c.Mutation(MutationGroup.Body, 301)!;
        Assert.Equal("Cactus bod", m.Label);
        Assert.Equal(MutationKind.Mutation, m.Kind);
        Assert.Equal("Thorny.", m.Description);
        Assert.Equal(-1, m.StatModifiers[StatKind.Strength]);
        Assert.Equal(2, m.StatModifiers[StatKind.Constitution]);
        Assert.Equal(MutationKind.BirthDefect, c.Mutation(MutationGroup.Body, 700)!.Kind);
        var missing = c.Mutation(MutationGroup.Eyes, -2)!;
        Assert.Equal(MutationKind.BirthDefect, missing.Kind);
        Assert.Equal("Blind.", missing.Description);
    }

    [Fact]
    public void Humanize_splits_ids_for_display()
    {
        Assert.Equal("Boost Spell Range 2", GameCatalog.Humanize("BoostSpellRange2"));
    }
}
