using CatManager.Core.Colony;
using CatManager.Core.Models;
using Xunit;

namespace CatManager.Tests;

public class RetirementTests
{
    private const ulong Owned = (ulong)CatStatusBits.Owned;
    private const ulong Retired = (ulong)CatStatusBits.Retired;

    private static CatRecord Cat(ulong flags, byte act = 0, byte chapter = 0, byte[]? kills = null) =>
        ColonyTests.Cat(1, b =>
        {
            b.Flags = flags;
            b.Act = act;
            b.Chapter = chapter;
            b.BossKills = kills ?? [];
        });

    [Fact]
    public void Status_is_no_retired_or_super_retired()
    {
        Assert.Equal(RetirementStatus.No, Retirement.Of(Cat(Owned)));
        Assert.Equal(RetirementStatus.Retired, Retirement.Of(Cat(Owned | Retired, 1, 2)));
        Assert.Equal(RetirementStatus.SuperRetired, Retirement.Of(Cat(Owned | Retired, 1, 3, [0])));
        Assert.Equal(["No", "Retired", "Super Retired"], new[] { RetirementStatus.No, RetirementStatus.Retired, RetirementStatus.SuperRetired }.Select(Retirement.Label));
    }

    [Theory]
    [InlineData(0, 1, false, 0)]   // act 0 (The Alley): the small bronze crown
    [InlineData(1, 1, false, 4)]
    [InlineData(1, 3, false, 6)]
    [InlineData(2, 2, false, 9)]
    [InlineData(3, 4, false, 15)]
    [InlineData(2, 9, false, 11)]  // chapter beyond 4: the biggest crown of the row
    [InlineData(1, 3, true, 22)]   // Super Retired: the same crown, burning
    [InlineData(0, 0, true, 16)]   // Super Retired without retiring first: the small bronze crown, burning
    public void Crown_frame_by_act_chapter_and_super_retired(int act, int chapter, bool super, int frame) =>
        Assert.Equal(frame, Retirement.CrownFrame(Cat(super ? Owned : Owned | Retired, (byte)act, (byte)chapter, super ? [0] : null)));

    [Fact]
    public void No_crown_without_retirement() => Assert.Null(Retirement.CrownFrame(Cat(Owned, 2, 2)));
}
