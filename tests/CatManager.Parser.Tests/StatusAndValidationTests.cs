using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.Parser.Tests.Support;
using CatManager.SaveParser;
using CatManager.SaveParser.Records;

namespace CatManager.Parser.Tests;

public class StatusAndValidationTests
{
    private static CatRecord Cat(CatRecordBuilder b)
    {
        var (data, framing) = CatBlobDecoder.Decode(CatRecordBuilder.Compress(b.Build()));
        return CatRecordReader.Read(new CatId(5), data, framing);
    }

    private const ulong Owned = 1, Dead = 1 << 5, OldAge = 1 << 10, Tink = 1 << 13, Battle = 1 << 18, Adventure = 1 << 19;

    [Theory]
    [InlineData(Owned | Dead | OldAge, CatStatus.Dead)]
    [InlineData(Owned | Tink, CatStatus.Departed)]
    [InlineData(Owned | Adventure, CatStatus.OnAdventure)]
    [InlineData(Owned, CatStatus.Unknown)]
    public void Status_is_derived_from_flags(ulong flags, CatStatus expected)
    {
        var cat = Cat(new CatRecordBuilder { Flags = flags, CampaignDead = (flags & Dead) != 0 });
        Assert.Equal(expected, CatStatusResolver.Resolve(cat, null, false).Status);
    }

    [Fact]
    public void House_membership_gives_room()
    {
        var w = CatStatusResolver.Resolve(Cat(new CatRecordBuilder { Flags = Owned }), "Attic", false);
        Assert.Equal((CatStatus.InHouse, "Attic"), (w.Status, w.Room));
    }

    [Fact]
    public void Death_cause_is_only_named_when_recorded()
    {
        Assert.Equal(DeathCause.Battle, CatStatusResolver.Resolve(Cat(new CatRecordBuilder { Flags = Dead | Battle, CampaignDead = true }), null, false).DeathCause);
        Assert.Equal(DeathCause.NotRecorded, CatStatusResolver.Resolve(Cat(new CatRecordBuilder { Flags = Dead, CampaignDead = true }), null, false).DeathCause);
    }

    [Fact]
    public void Departure_names_the_recipient()
    {
        Assert.Equal(DepartureRecipient.Tink, CatStatusResolver.Resolve(Cat(new CatRecordBuilder { Flags = Owned | Tink }), null, false).DepartedTo);
    }

    private static PedigreeData Pedigree(double coi) => new(
        new Dictionary<CatId, PedigreeEntry> { [new CatId(5)] = new(new CatId(5), null, null, coi) }, [], new HashSet<CatId>());

    [Fact]
    public void Consistent_cat_has_no_warnings()
    {
        Assert.Empty(CatRecordValidator.Validate(Cat(new CatRecordBuilder()), Pedigree(0.125)));
    }

    [Fact]
    public void Injury_stats_that_do_not_match_the_counters_are_flagged()
    {
        var cat = Cat(new CatRecordBuilder { InjuryStats = [0, 0, 0, 0, 0, 0, 0] });
        Assert.Contains(CatRecordValidator.Validate(cat, Pedigree(0.125)), i => i.Message.Contains("injury", StringComparison.Ordinal));
    }

    [Fact]
    public void Coi_that_differs_from_the_pedigree_is_flagged()
    {
        Assert.Contains(CatRecordValidator.Validate(Cat(new CatRecordBuilder()), Pedigree(0.25)), i => i.Message.Contains("COI", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_pedigree_entry_and_flag_mismatch_are_flagged()
    {
        var issues = CatRecordValidator.Validate(Cat(new CatRecordBuilder { Flags = Dead, CampaignDead = false, SexDup = 0 }),
            new PedigreeData(new Dictionary<CatId, PedigreeEntry>(), [], new HashSet<CatId>())).ToList();
        Assert.Contains(issues, i => i.Message.Contains("no entry", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Message.Contains("dead", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Message.Contains("duplicate", StringComparison.Ordinal));
    }
}
