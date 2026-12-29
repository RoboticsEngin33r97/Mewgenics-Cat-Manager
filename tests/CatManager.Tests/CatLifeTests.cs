using System.Text;
using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.GameData.CatArt;
using CatManager.GameData.Swf;
using CatManager.SaveParser;
using CatManager.Tests.Support;

namespace CatManager.Tests;

/// <summary>Voices, WAV decoding, pitch, the idle behaviour and the animation poses.</summary>
public class CatLifeTests
{
    // Written for the test in the layout of the game's voice files; not taken from the game.
    private const string VoiceGon = """
        #include voice_template.gon
        #define NORMAL_PARAMS
            limit_amount 0
        #end
        SetName "Test voice"
        Folder "voices/test1"
        SoundEffectGroups {
            Normal {
                files [normal01.wav normal02.wav]
                #NORMAL_PARAMS
            }
            Purr {
                files [purr1.wav]
                pitch_range [.8, 1.2]
                volume .5
            }
            Broken { volume 1 }
        }
        """;

    [Fact]
    public void Voice_file_groups_are_read_and_preprocessor_lines_skipped()
    {
        var voice = CatVoiceLibrary.Parse("test1", VoiceGon);
        Assert.Equal("voices/test1", voice.Folder);
        Assert.Equal(["normal01.wav", "normal02.wav"], voice.Group("normal")!.Files);
        Assert.Equal((1.0, 1.0), voice.Group("Normal")!.Pitch);
        var purr = voice.Group("Purr")!;
        Assert.Equal((0.8, 1.2), purr.Pitch);
        Assert.Equal((0.5, 0.5), purr.Volume);
        Assert.Null(voice.Group("Broken")); // no files: not a playable group
        Assert.Null(voice.Group("Hiss"));
    }

    [Fact]
    public void Pcm16_wav_is_decoded()
    {
        var clip = WavReader.Read(Wav(1, 1, 22050, 16, Pcm16(0, 16384, -32768, 32767)));
        Assert.Equal(22050, clip.SampleRate);
        Assert.Equal(1, clip.Channels);
        Assert.Equal([0f, 0.5f, -1f, 32767 / 32768f], clip.Samples);
        Assert.Equal(4 / 22050.0, clip.Seconds, 12);
    }

    [Fact]
    public void Unsupported_or_broken_wav_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => WavReader.Read(Wav(2, 1, 44100, 4, [1, 2, 3, 4]))); // ADPCM
        Assert.Throws<InvalidDataException>(() => WavReader.Read(Encoding.ASCII.GetBytes("not a wav file")));
    }

    [Fact]
    public void Pitch_is_a_playback_rate_and_stereo_is_mixed_to_mono()
    {
        var ramp = new AudioClip([.. Enumerable.Range(0, 101).Select(i => i / 100f)], 1000, 1);
        var same = Resampler.ToMono(ramp, 1, 1000);
        Assert.Equal(ramp.Samples, same);

        var up = Resampler.ToMono(ramp, 2, 1000); // an octave up: half as long
        Assert.Equal(51, up.Length);
        Assert.Equal(0.5f, up[25], 5);

        var down = Resampler.ToMono(ramp, 0.5, 1000); // an octave down: twice as long, interpolated
        Assert.Equal(201, down.Length);
        Assert.Equal(0.005f, down[1], 5);

        var stereo = new AudioClip([1f, 0f, 0.5f, 0.5f], 1000, 2);
        Assert.Equal([0.25f, 0.25f], Resampler.ToMono(stereo, 1, 1000, volume: 0.5f));
    }

    private static readonly Dictionary<string, int> Frames = new()
    {
        ["idleF"] = 60, ["TankIdleF"] = 120, ["kneadF"] = 30, ["cleanF"] = 30, ["scratchearF"] = 30, ["tailwagF"] = 30,
        ["sleepStartF"] = 10, ["sleepLoopF"] = 20, ["sleepEndF"] = 10, ["chuckleF"] = 15,
    };

    private static CatBehaviour Behaviour(string idle = "idleF", int seed = 1, CatBehaviourTiming? timing = null) =>
        new(idle, l => Frames.TryGetValue(l, out var n) ? n : null, 60, new Random(seed), timing);

    [Fact]
    public void Idle_loops_and_an_unknown_class_idle_falls_back_to_the_house_idle()
    {
        var quiet = new CatBehaviourTiming((1000, 1000), (1000, 1000), (1000, 1000), 0.1, 0);
        var b = Behaviour("TankIdleF", timing: quiet);
        Assert.Equal("TankIdleF", b.IdleLabel);
        b.Advance(1.5); // 90 frames
        Assert.Equal(90, b.Frame);
        b.Advance(0.5); // 120 → wraps to 0
        Assert.Equal(0, b.Frame);
        Assert.Equal("TankIdleF", b.Label);

        Assert.Equal("idleF", Behaviour("NoSuchIdleF").IdleLabel);
    }

    [Fact]
    public void Activities_start_after_the_idle_time_and_return_to_idle()
    {
        var timing = new CatBehaviourTiming((2, 2), (1000, 1000), (1000, 1000), 0.1, 0);
        for (var seed = 0; seed < 20; seed++)
        {
            var b = Behaviour(seed: seed, timing: timing);
            var labels = new HashSet<string>();
            for (var t = 0; t < 600; t++)
            {
                b.Advance(1 / 60.0);
                labels.Add(b.Label);
            }

            Assert.Contains("idleF", labels);
            Assert.True(labels.Count > 1, $"seed {seed}: an activity should have started within 10 s");
            Assert.All(labels, l => Assert.True(Frames.ContainsKey(l), l)); // toidleF is skipped: not in this set
        }
    }

    [Fact]
    public void Sleep_purrs_meows_open_the_mouth_and_petting_chuckles()
    {
        var timing = new CatBehaviourTiming((0.01, 0.01), (1.0, 1.0), (1000, 1000), 0.1, 0);
        var sounds = new List<(string Label, CatSoundRequest Sound)>();
        for (var seed = 0; seed < 40 && !sounds.Any(s => s.Label == "sleepLoopF"); seed++)
        {
            var b = Behaviour(seed: seed, timing: timing);
            for (var t = 0; t < 600; t++)
            {
                foreach (var s in b.Advance(1 / 60.0))
                {
                    sounds.Add((b.Label, s));
                }
            }
        }

        Assert.Contains(sounds, s => s.Label == "sleepLoopF" && s.Sound is { Group: "Purr", OpenMouth: false });
        Assert.Contains(sounds, s => s.Label == "kneadF" && s.Sound.Group == "Purr");
        Assert.All(sounds.Where(s => s.Sound.Group is "Normal" or "Happy"), s => Assert.Equal("idleF", s.Label)); // meows only while idle
        Assert.All(sounds.Where(s => s.Sound.Group is "Normal"), s => Assert.True(s.Sound.OpenMouth));

        var pet = Behaviour(timing: new CatBehaviourTiming((1000, 1000), (1000, 1000), (1000, 1000), 0.1, 0));
        var chuckle = Assert.Single(pet.Play(CatBehaviour.Petted));
        Assert.Equal(new CatSoundRequest("Happy", true), chuckle);
        Assert.Equal("chuckleF", pet.Label);
        Assert.True(pet.Busy);
        pet.OpenMouth(0.2);
        Assert.Equal(CatFace.MouthOpen, pet.Face);
        pet.Advance(0.3);
        Assert.Equal(CatFace.Normal, pet.Face & CatFace.MouthOpen);
        pet.Sounds = false;
        Assert.Empty(pet.Play(CatBehaviour.Petted));
    }

    [Fact]
    public void A_held_cat_is_petted_until_let_go_and_finishes_the_stroke()
    {
        var quiet = new CatBehaviourTiming((1000, 1000), (1000, 1000), (1000, 1000), 0.1, 0);
        CatBehaviour Cat() => new("idleF", l => l == CatBehaviour.PettingLabel ? 199 : Frames.TryGetValue(l, out var n) ? n : null, 60, new Random(1), quiet);

        // Held: loops, purring anew each round.
        var b = Cat();
        Assert.Equal(new CatSoundRequest("Purr", false), Assert.Single(b.StartPetting()));
        Assert.Empty(b.StartPetting()); // already petted
        var purrs = 0;
        for (var t = 0; t < 600; t++)
        {
            purrs += b.Advance(1 / 60.0).Count(s => s.Group == "Purr");
            Assert.Equal(CatBehaviour.PettingLabel, b.Label);
        }

        Assert.Equal(3, purrs); // 600 frames of a clip of 199

        // Let go at frame 3 of a round: the stroke is finished first.
        b.StopPetting();
        b.Advance(60 / 60.0);
        Assert.True(b.Busy);
        b.Advance(10 / 60.0);
        Assert.Equal("idleF", b.Label);

        // A quick click gives one whole stroke.
        b = Cat();
        b.StartPetting();
        b.StopPetting();
        b.Advance((CatBehaviour.StrokeFrames - 1) / 60.0);
        Assert.Equal(CatBehaviour.PettingLabel, b.Label);
        b.Advance(2 / 60.0);
        Assert.Equal("idleF", b.Label);

        // It interrupts whatever the cat is doing, and nothing of that comes back.
        b.Play(CatBehaviour.Activities.Single(a => a.Name == "sleep"));
        b.StartPetting();
        Assert.Equal(CatBehaviour.PettingLabel, b.Label);
        b.StopPetting();
        b.Advance(1.2);
        Assert.Equal("idleF", b.Label);

        // Without the game's animation the cat chuckles once, as before.
        var old = Behaviour(timing: quiet);
        old.StartPetting();
        Assert.Equal("chuckleF", old.Label);
        Assert.Empty(old.StartPetting());
    }

    [Fact]
    public void A_face_blends_into_another()
    {
        var faces = FaceExpression.Read(CatManager.GameData.GonParser.Parse("faces { default { face_offset [10 0] } petted { mouth smile face_offset [10 10] eyes closed ear_rotation [-7, -7] } petted2 { mouth smile face_offset [10 20] eyes closed ear_rotation [-13, -13] } }"));
        Assert.Equal(CatFace.EyesClosed | CatFace.MouthSmile, faces["petted"].Face);
        Assert.Equal((-7, -7), faces["petted"].EarRotation);
        Assert.Equal(faces["petted"], faces["petted"].Towards(faces["petted2"], 0));
        Assert.Equal(faces["petted2"], faces["petted"].Towards(faces["petted2"], 1));
        var half = faces["petted"].Towards(faces["petted2"], 0.5);
        Assert.Equal((15, (-10, -10)), (half.OffsetY, half.EarRotation));
    }

    [GameInstalledFact]
    public async Task The_games_petting_and_event_results_play_with_the_cats_own_parts()
    {
        var composer = CatArtComposer.Load(GpakArchive.Open(GameInstall.Package!));
        var look = CatLook.From((await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!)).Cats.Values.First().Appearance);

        // One stroke is 66 frames; the clip holds three and one more frame.
        Assert.Equal((3 * CatBehaviour.StrokeFrames) + 1, composer.Animation(CatBehaviour.PettingLabel)!.Frames);
        Assert.Equal(composer.HeadAt(CatBehaviour.PettingLabel, 0), composer.HeadAt(CatBehaviour.PettingLabel, CatBehaviour.StrokeFrames));
        var stroke = Enumerable.Range(0, CatBehaviour.StrokeFrames).Select(f => Ids(composer.Pose(look, CatBehaviour.PettingLabel, f)!.Root)).ToList();
        Assert.Contains(stroke, s => !s.SequenceEqual(stroke[0]));

        // One bob, which the game repeats; the light under the cat is left out.
        const string veryGood = CatArtComposer.VeryGoodResult, good = CatArtComposer.GoodResult;
        Assert.Equal(24, composer.Animation(veryGood)!.Frames);
        Assert.Equal(composer.HeadAt(veryGood, 0), composer.HeadAt(veryGood, 24));
        Assert.NotEqual(composer.HeadAt(veryGood, 0), composer.HeadAt(veryGood, 12));
        Assert.True(AllPaletted(composer.Pose(look with { Worn = null }, veryGood, 5)!.Root));

        // Sitting among stars, which are not cat parts.
        Assert.Equal(290, composer.Animation(good)!.Frames);
        Assert.False(AllPaletted(composer.Pose(look with { Worn = null }, good, 5)!.Root));

        // Both are offered in the Photo Studio only: a living cat never does them by itself.
        foreach (var label in new[] { good, veryGood })
        {
            Assert.Contains(label, composer.AnimationLabels);
            Assert.Contains(PhotoPoses.All, p => p.Label == label);
            Assert.DoesNotContain(label, CatBehaviour.Labels);
        }

        // Same size as the other poses.
        static double Size(SwfMatrix m) => Math.Sqrt(Math.Abs((m.A * m.D) - (m.B * m.C)));
        Assert.All([good, veryGood], l => Assert.InRange(Size(composer.HeadAt(l, 0)!.Value) / Size(composer.HeadAt("idleF", 0)!.Value), 0.9, 1.15));

        static bool AllPaletted(ArtNode n) => n switch
        {
            ArtShape s => s.Paletted, // only cat parts are
            ArtGroup g => g.Children.All(AllPaletted),
            ArtClip c => c.Children.All(AllPaletted),
            _ => true,
        };
    }

    [Fact]
    public void Blinks_close_the_eyes_briefly()
    {
        var b = Behaviour(timing: new CatBehaviourTiming((1000, 1000), (1000, 1000), (1, 1), 0.1, 0));
        b.Advance(0.5);
        Assert.Equal(CatFace.Normal, b.Face);
        b.Advance(0.55);
        Assert.Equal(CatFace.EyesClosed, b.Face);
        b.Advance(0.15);
        Assert.Equal(CatFace.Normal, b.Face);
    }

    [Fact]
    public void A_character_placed_later_starts_its_own_timeline_there()
    {
        var swf = SwfDocument.Load(new SwfBuilder()
            .Shape(1, (10, 20, 30, 255), (0, 0), (10, 0), (0, 10))
            .Sprite(2, [(1, 1, "a", 0, 0)], [(1, 1, null, 5, 0), (2, 1, "b", 0, 0)])
            .Build(compress: false));
        Assert.Equal(0, Assert.Single(swf.DisplayList(2, 0)).PlacedAt);
        var f1 = swf.DisplayList(2, 1); // the builder removes and places again every frame: both restart at frame 1
        Assert.Equal([1, 1], f1.Select(p => p.PlacedAt));
        Assert.True(swf.FrameRate > 0);
    }

    [GameInstalledFact]
    public async Task Real_cats_animate_and_speak_with_the_installed_game()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var composer = CatArtComposer.Load(gpak);
        Assert.True(composer.CanAnimate);
        foreach (var label in new[] { "idleF", "kneadF", "cleanF", "scratchearF", "tailwagF", "sleepStartF", "sleepLoopF", "sleepEndF", "chuckleF", "TankIdleF" })
        {
            Assert.True(composer.Animation(label) is { Frames: > 1, FrameRate: > 0 }, label);
        }

        var voices = new CatVoiceLibrary(gpak);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        Assert.All(snapshot.Cats.Values, c => Assert.NotNull(voices.Voice(c.Appearance.Voice)));
        foreach (var cat in snapshot.Cats.Values.Take(12))
        {
            var look = CatLook.From(cat.Appearance);
            var idle = composer.Pose(look, "idleF", 30)!;
            var blink = composer.Pose(look, "idleF", 30, CatFace.EyesClosed | CatFace.MouthOpen)!;
            Assert.NotEqual(Ids(idle.Root), Ids(blink.Root));
            Assert.NotEqual(Ids(idle.Root), Ids(composer.Pose(look, "cleanF", 40)!.Root));

            var voice = voices.Voice(cat.Appearance.Voice);
            Assert.NotNull(voice);
            foreach (var group in new[] { "Normal", "Happy", "Purr" })
            {
                var g = voice.Group(group);
                Assert.NotNull(g);
                Assert.All(g.Files, f => Assert.True(voices.Clip(voice, f) is { Seconds: > 0.05 }, $"{voice.Name}/{f}"));
            }
        }
    }

    private static List<(int, double, double)> Ids(ArtNode n)
    {
        var list = new List<(int, double, double)>();
        void Walk(ArtNode x, double tx, double ty)
        {
            switch (x)
            {
                case ArtShape s: list.Add((s.Shape.Id, Math.Round(tx), Math.Round(ty))); break;
                case ArtGroup g: foreach (var c in g.Children) { Walk(c, tx + g.Matrix.Tx, ty + g.Matrix.Ty); } break;
                case ArtClip c: foreach (var k in c.Children) { Walk(k, tx, ty); } break;
            }
        }

        Walk(n, 0, 0);
        return list;
    }

    private static byte[] Pcm16(params short[] samples) => [.. samples.SelectMany(BitConverter.GetBytes)];

    private static byte[] Wav(int format, int channels, int rate, int bits, byte[] data)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + data.Length);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)format);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * channels * bits / 8);
        w.Write((short)(channels * bits / 8));
        w.Write((short)bits);
        w.Write("data"u8);
        w.Write(data.Length);
        w.Write(data);
        return ms.ToArray();
    }
}

public class GameIconTests
{
    [Fact]
    public void Status_icons_use_the_keyword_frame_counted_from_one()
    {
        var swf = SwfDocument.Load(new SwfBuilder()
            .Shape(1, (10, 20, 30, 255), (0, 0), (10, 0), (0, 10))
            .Sprite(2, [(1, 1, null, 0, 0)], [], [(1, 1, null, 0, 0)])
            .Symbols((2, GameIconLibrary.StatusClip))
            .Build(compress: false));
        var keywords = GonParser.Parse("RandomInjury { icon_frame 3 }\nCursed { icon_frame 2 }\nBleed { name \"x\" }\nFar { icon_frame 99 }");
        var icons = new GameIconLibrary(null, swf, keywords);
        Assert.NotNull(icons.Draw(GameIconKind.Status, "randominjury")); // frame 2: one shape
        Assert.Null(icons.Draw(GameIconKind.Status, "Cursed")); // frame 1 is empty
        Assert.False(icons.Has(GameIconKind.Status, "Bleed")); // no icon_frame
        Assert.False(icons.Has(GameIconKind.Status, "Far")); // beyond the clip
        Assert.False(icons.Has(GameIconKind.Ability, "Shank")); // no ability_icons.swf
        Assert.Equal("Cursed", GameIconLibrary.InjuryKeyword(10));
        Assert.Equal("RandomInjury", GameIconLibrary.InjuryKeyword(0));
    }

    [GameInstalledFact]
    public async Task Every_ability_passive_and_disorder_of_the_real_save_has_a_game_icon()
    {
        var gpak = GpakArchive.Open(GameInstall.Package!);
        var icons = GameIconLibrary.Load(gpak);
        var catalog = GameCatalog.Load(gpak);
        var snapshot = await new SaveFileReader().ReadAsync(GameInstall.Save("steamcampaign01.sav")!);
        var missing = new List<string>();
        foreach (var a in snapshot.Cats.Values.SelectMany(c => c.Abilities.Basic.Concat(c.Abilities.Accessible).Concat(c.Abilities.Inherited))
                     .Where(a => !Core.Models.CatAbilities.IsEmpty(a)).Distinct())
        {
            var icon = catalog.Ability(a)?.Icon ?? a;
            if (icons.Draw(GameIconKind.Ability, icon) is null && a != "DefaultMove") // plain movement has no ability icon in the game
            {
                missing.Add($"ability {a} ({icon})");
            }
        }

        foreach (var p in snapshot.Cats.Values.SelectMany(c => c.Abilities.Passives.Concat(c.Abilities.DisorderSlots)).Where(p => !Core.Models.CatAbilities.IsEmpty(p.Id)).DistinctBy(p => (p.Id, p.Level)))
        {
            var icon = catalog.Passive(p.Id)?.IconFor(p.Level) ?? p.Id;
            if (icons.Draw(GameIconKind.Passive, icon) is null)
            {
                missing.Add($"passive {p.Id} {p.Level} ({icon})");
            }
        }

        Assert.True(missing.Count == 0, string.Join(", ", missing));
        Assert.NotNull(icons.Draw(GameIconKind.Status, "RandomInjury"));
        Assert.NotNull(icons.Draw(GameIconKind.Status, "Cursed"));
    }
}
