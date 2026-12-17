using CatManager.Analytics;
using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.GameData.CatArt;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class AnimationSoundTests
{
    // Written for the test in the layout of the game's audio/combat_sfx.gon; not taken from the game.
    private const string EffectsGon = """
        SetName CombatSFX
        Folder combat_sfx
        Channels { main { volume 1.1 } }
        SoundEffectGroups {
            SE_CatFoleyShort {
                files [foley_01.wav foley_02.wav]
            }
            Ani_Cat_scratchear_Frame2 {
                extra_events SE_CatFoleyShort
            }
            Ani_Cat_scratchear_Frame19 {
                files [scratchear_01.wav scratchear_02.wav]
                pitch_range [.9, 1.1]
            }
            Ani_Cat_scratchear_Frame35 {
                files scratchear_03.wav
                pitch range [.5, .5]
                volume .5
            }
            Ani_HouseCat_scratching_Frame26 {
                files [other.wav]
            }
        }
        """;

    [Fact]
    public void Animation_sounds_are_found_by_rig_animation_and_frame()
    {
        var bank = GameSoundBank.Parse(EffectsGon);
        Assert.Equal("combat_sfx", bank.Folder);

        // The catanis.swf label has a facing letter (F) the sound names drop; the game counts frames from 1.
        var cues = bank.Cues("Cat", "scratchearF");
        Assert.Equal([1, 18, 34], cues.Select(c => c.Frame));
        Assert.Empty(bank.Cues("Cat", "kneadF"));

        var scratch = Assert.Single(bank.Resolve("Ani_Cat_scratchear_Frame19"));
        Assert.Equal(["scratchear_01.wav", "scratchear_02.wav"], scratch.Files);
        Assert.Equal((0.9, 1.1), scratch.Pitch);
        Assert.Equal((0.5, 0.5), Assert.Single(bank.Resolve("Ani_Cat_scratchear_Frame35")).Volume);
        Assert.Equal((0.5, 0.5), Assert.Single(bank.Resolve("Ani_Cat_scratchear_Frame35")).Pitch); // the game's "pitch range" typo

        // A group without files of its own plays the groups it names.
        Assert.Equal("SE_CatFoleyShort", Assert.Single(bank.Resolve("Ani_Cat_scratchear_Frame2")).Name);
    }

    private static CatBehaviour Scratching(bool effects)
    {
        var bank = GameSoundBank.Parse(EffectsGon);
        var frames = new Dictionary<string, int> { ["idleF"] = 60, ["scratchearF"] = 60 };
        var quiet = new CatBehaviourTiming((1000, 1000), (1000, 1000), (1000, 1000), 0.1, 0);
        var b = new CatBehaviour("idleF", l => frames.TryGetValue(l, out var n) ? n : null, 60, new Random(1), quiet,
            l => bank.Cues("Cat", l)) { Effects = effects };
        b.Play(CatBehaviour.Activities.Single(a => a.Name == "scratchearF"));
        return b;
    }

    [Fact]
    public void Scratching_plays_the_game_sounds_on_their_frames_once_each()
    {
        var b = Scratching(effects: true);
        var heard = new List<string>();
        for (var i = 0; i < 59; i++)
        {
            heard.AddRange(b.Advance(1.0 / 60).Where(s => s.IsEffect).Select(s => s.Group));
        }

        Assert.Equal(["Ani_Cat_scratchear_Frame2", "Ani_Cat_scratchear_Frame19", "Ani_Cat_scratchear_Frame35"], heard);
        Assert.All(heard, g => Assert.StartsWith("Ani_Cat_", g, StringComparison.Ordinal));
    }

    [Fact]
    public void Effect_sounds_can_be_switched_off()
    {
        var b = Scratching(effects: false);
        Assert.DoesNotContain(Enumerable.Range(0, 59).SelectMany(_ => b.Advance(1.0 / 60)), s => s.IsEffect);
    }

    [GameInstalledFact]
    public void The_installed_game_has_scratching_sounds_for_the_scratch_animation()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var library = new CatVoiceLibrary(gpak);
        var bank = GameSoundBank.Parse(gpak.ReadText(CatVoiceLibrary.EffectsFile)); // throws with the reason if unreadable
        Assert.NotNull(library.Effects);
        var cues = bank.Cues("Cat", "scratchearF");
        Assert.True(cues.Count >= 3, "scratchear cues: " + cues.Count);
        var files = cues.SelectMany(c => bank.Resolve(c.Group)).SelectMany(g => g.Files).Distinct().ToList();
        Assert.Contains(files, f => f.StartsWith("cat_scratchear_", StringComparison.Ordinal));
        Assert.All(files, f => Assert.NotNull(library.Clip(bank.Folder, f)));

        foreach (var animation in new[] { "kneadF", "sleepStartF", "sleepEndF", "chuckleF" })
        {
            Assert.True(bank.Cues("Cat", animation).Count > 0, animation);
        }

        // The game comments its cleaning sound out (/* ... */), so cleaning is silent there and here.
        Assert.Empty(bank.Cues("Cat", "cleanF"));
    }
}

public class HumorTests
{
    private const string Csv = """
        KEY,en,notes
        Q_TANK_1,Is anyone else hungry?,
        Q_ANY_1,Meow.,
        NPC_TINK_TINK_TIPS_INBREEDING_1,[m:default]Inbreeding may sound cool,
        NPC_TINK_TINK_TIPS_INBREEDING_2,[m:paranoid]U G L Y !,
        NPC_TINK_TINK_TIPS_COMFORT_1,[m:default]See this thing? [img:comfort] That icon is Comfort!,
        NPC_TINK_TINK_TIPS_COMFORT_2,High Comfort[img:comfort] is vital.,
        NPC_BUTCH_BUTCH_TIPS_INTRO_1,Hit things.,
        """;

    private const string QuotesGon = """
        embark_quotes {
            Tank [ Q_TANK_1 ]
            Colorless [ Q_ANY_1 ]
        }
        """;

    private static GameCatalog Catalog() =>
        GameCatalog.FromParts(GameTextTable.Parse(Csv), [("data/catquotes.gon", GonParser.Parse(QuotesGon))]);

    [Fact]
    public void Npc_tips_are_dialogues_in_order_with_icons_named_in_brackets()
    {
        var tips = Catalog().Tips;
        var comfort = tips.Single(t => t.Topic == "COMFORT");
        Assert.Equal("Tink", comfort.Npc);
        Assert.Equal(["See this thing? [Comfort] That icon is Comfort!", "High Comfort is vital."], comfort.Lines);
        Assert.Equal(["Inbreeding may sound cool", "U G L Y !"], tips.Single(t => t.Topic == "INBREEDING").Lines);
        Assert.Equal("Butch", tips.Single(t => t.Topic == "INTRO").Npc);
    }

    [Fact]
    public void Cats_say_their_class_lines_and_unknown_classes_fall_back_to_colorless()
    {
        var catalog = Catalog();
        var rng = new Random(1);
        Assert.Equal(["Is anyone else hungry?"], ColonyHumor.CatLine(catalog, "Ozy", "Tank", rng)!.Lines);
        var other = ColonyHumor.CatLine(catalog, "Ozy", "Mage", rng)!;
        Assert.Equal(["Meow."], other.Lines);
        Assert.True(other.FromGame);
        Assert.Equal("Ozy", other.Speaker);
        Assert.Null(ColonyHumor.CatLine(GameCatalog.FromParts(GameTextTable.Parse("KEY,en\n"), []), "Ozy", "Tank", rng));
    }

    [Fact]
    public void Tink_gives_the_inbreeding_tip_first_when_asked_and_the_app_marks_its_own_jokes()
    {
        var catalog = Catalog();
        var tip = ColonyHumor.Tip(catalog, new Random(5), ColonyHumor.BreedingTopics, preferFirst: true, npc: "Tink")!;
        Assert.Equal("Inbreeding may sound cool", tip.Lines[0]);
        Assert.All(Enumerable.Range(0, 20).Select(i => ColonyHumor.Tip(catalog, new Random(i), ColonyHumor.BreedingTopics, npc: "Tink")!),
            t => Assert.Equal("Tink", t.Speaker));

        var gone = ColonyHumor.GoneLine("Ozy", Core.Models.CatStatus.Dead, new Random(1));
        Assert.False(gone.FromGame);
        Assert.Contains("Ozy", gone.Lines[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0, "Fresh blood")]
    [InlineData(0.05, "Distant cousins")]
    [InlineData(0.30, "family stick")]
    [InlineData(0.95, "single dot")]
    public void Inbreeding_quips_follow_the_coefficient(double coi, string expected) =>
        Assert.Contains(expected, ColonyHumor.InbreedingQuip(coi), StringComparison.Ordinal);

    [GameInstalledFact]
    public void The_installed_game_has_cat_lines_for_every_class_and_tinks_breeding_tips()
    {
        var catalog = GameCatalog.Load(GpakArchive.Open(GameInstall.Package!));
        foreach (var c in catalog.Classes)
        {
            Assert.True(catalog.CatQuotes(c.Id).Count > 0, c.Id);
        }

        var tink = catalog.Tips.Where(t => t.Npc == "Tink").ToList();
        Assert.Contains(tink, t => t.Topic == "INBREEDING");
        Assert.All(catalog.Tips.SelectMany(t => t.Lines), l => Assert.DoesNotContain("[m:", l, StringComparison.Ordinal));
    }
}
