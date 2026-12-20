using CatManager.Core.Models;
using CatManager.Parser.Tests.Support;
using CatManager.SaveParser.Binary;
using CatManager.SaveParser.Records;

namespace CatManager.Parser.Tests;

public class CatRecordReaderTests
{
    private static CatRecord Parse(CatRecordBuilder b, long id = 42)
    {
        var (data, framing) = CatBlobDecoder.Decode(CatRecordBuilder.Compress(b.Build()));
        return CatRecordReader.Read(new CatId(id), data, framing);
    }

    [Fact]
    public void Round_trips_every_field_of_a_format_19_record()
    {
        var cat = Parse(new CatRecordBuilder { BossKills = [2] });

        Assert.Equal(new CatId(42), cat.Id);
        Assert.Equal(19u, cat.FormatVersion);
        Assert.Equal("A", cat.BlobFraming);
        Assert.Equal("Testy", cat.Name);
        Assert.Equal(Sex.Female, cat.Sex);
        Assert.True(cat.Flags.HasFlag(CatStatusBits.Owned));
        Assert.True(cat.Flags.HasFlag(CatStatusBits.Retired));
        Assert.Null(cat.Personality.Lover);
        Assert.Equal(new CatId(7), cat.Personality.Rival);
        Assert.Equal(1.1, cat.Personality.Fertility);

        Assert.Equal(new StatBlock(7, 6, 5, 4, 3, 7, 6), cat.Stats.Heritable);
        Assert.Equal(new StatBlock(1, 0, 2, 0, 0, 0, 1), cat.Stats.Levelling);
        Assert.Equal(new StatBlock(7, 6, 7, 4, 3, 7, 7), cat.Stats.Current);
        Assert.Equal(38, cat.Stats.Heritable.Total);

        Assert.Equal(14, cat.Appearance.Parts.Count);
        Assert.True(cat.Appearance[BodyPartSlot.LeftEar].IsMutationTableEntry);
        Assert.True(cat.Appearance[BodyPartSlot.Mouth].IsMissing);
        Assert.Equal("voice_a", cat.Appearance.Voice);

        Assert.Null(cat.Campaign.Hp);
        Assert.Single(cat.Campaign.EventStatModifiers);
        Assert.Equal(["DefaultMove", "BasicAttack"], cat.Abilities.Basic);
        Assert.Equal(["Roll", "Fireball", "None", "None"], cat.Abilities.Accessible);
        Assert.Equal("Roll", cat.Abilities.Inherited[0]);
        Assert.Equal(new PassiveSlot("HotBlooded", 1), cat.Abilities.Passives[0]);
        Assert.Equal(new PassiveSlot("Paranoia", 2), cat.Abilities.DisorderSlots[0]);

        Assert.Equal(5, cat.Equipment.Count);
        Assert.Equal("Pipe", cat.Equipment[(int)EquipmentSlot.Weapon].Item!.Id);
        Assert.Null(cat.Equipment[(int)EquipmentSlot.Head].Item);

        Assert.Equal("Mage", cat.Collar);
        Assert.Equal(3, cat.Level);
        Assert.Equal(0.125, cat.CoefficientOfInbreeding);
        Assert.Equal(-2, cat.Birthday);
        Assert.Null(cat.DeathdayHouse);
        Assert.Equal(Lifestage.Midage, cat.Lifestage);
        Assert.Equal([2], cat.Progress.HouseBossKills);
        Assert.Equal(1, cat.Injuries.Total);
    }

    [Fact]
    public void Hp_is_reported_when_set()
    {
        Assert.Equal(20, Parse(new CatRecordBuilder { Hp = 20 }).Campaign.Hp);
    }

    [Fact]
    public void Deathday_is_kept_when_the_cat_died_in_the_house()
    {
        Assert.Equal(12, Parse(new CatRecordBuilder { Deathday = 12 }).DeathdayHouse);
    }

    [Fact]
    public void Unknown_format_version_is_rejected_not_guessed()
    {
        var ex = Assert.Throws<UnsupportedCatVersionException>(() => Parse(new CatRecordBuilder { Version = 20 }));
        Assert.Equal(20u, ex.Version);
    }

    [Fact]
    public void Trailing_bytes_mean_the_layout_changed()
    {
        Assert.Throws<SaveFormatException>(() => Parse(new CatRecordBuilder { Trailing = [0, 0, 0, 0] }));
    }

    [Fact]
    public void Truncated_record_is_rejected()
    {
        var bytes = new CatRecordBuilder().Build();
        Assert.Throws<SaveFormatException>(() => CatRecordReader.Read(new CatId(1), bytes[..^10], "A"));
    }

    [Fact]
    public void Unknown_equipment_version_is_rejected()
    {
        Assert.Throws<SaveFormatException>(() => Parse(new CatRecordBuilder { EquipmentVersion = 6 }));
    }

    [Fact]
    public void Blob_with_compressed_length_prefix_is_decoded_as_framing_B()
    {
        var record = new CatRecordBuilder().Build();
        var (data, framing) = CatBlobDecoder.Decode(CatRecordBuilder.Compress(record, withCompressedLength: true));
        Assert.Equal("B", framing);
        Assert.Equal(record, data);
    }

    [Fact]
    public void Corrupt_blob_is_rejected()
    {
        var blob = CatRecordBuilder.Compress(new CatRecordBuilder().Build());
        blob[0] ^= 0x40; // declared size no longer matches
        Assert.Throws<SaveFormatException>(() => CatBlobDecoder.Decode(blob));
    }
}
