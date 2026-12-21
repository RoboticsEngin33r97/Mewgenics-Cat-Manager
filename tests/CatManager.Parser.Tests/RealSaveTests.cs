using System.Security.Cryptography;
using CatManager.Core.Models;
using CatManager.Core.Save;
using CatManager.Parser.Tests.Support;
using CatManager.SaveParser;

namespace CatManager.Parser.Tests;

/// <summary>
/// Checks against a known save (game 1.1, day 27). Expected values were read once with this parser and
/// confirmed by its own cross-checks (COI on cat == pedigree, injury counters == stat deltas, full record consumption).
/// </summary>
public class RealSaveTests
{
    private const string Campaign = "steamcampaign01.sav";

    [RealSaveFact(Campaign)]
    public async Task Campaign_save_parses_completely_without_issues()
    {
        var s = await new SaveFileReader().ReadAsync(RealSaves.Find(Campaign)!);

        Assert.Empty(s.Issues);
        Assert.True(s.Version.IsSupported);
        Assert.Equal("1.1", s.Version.GameVersionString);
        Assert.Equal([19u], s.Version.CatRecordVersions);
        Assert.Equal(27, s.CurrentDay);
        Assert.Equal(59, s.Cats.Count);
        Assert.Equal(60, s.Pedigree!.Entries.Count);
        Assert.Equal(15, s.House.Count);
        Assert.Equal([57L, 54L, 60L, 53L], s.Adventure!.Members.Select(m => m.Value));
        Assert.Equal(9, s.Furniture.Count);
        Assert.NotNull(s.Unlocks);
        Assert.Contains("Fighter", s.Unlocks!.Classes);
    }

    [RealSaveFact(Campaign)]
    public async Task Known_cat_has_expected_values()
    {
        var s = await new SaveFileReader().ReadAsync(RealSaves.Find(Campaign)!);
        var cat = s.Cats[new CatId(23)];

        Assert.Equal("Lady Oscar", cat.Name);
        Assert.Equal(Sex.Female, cat.Sex);
        Assert.Equal("Tank", cat.Collar);
        Assert.Equal(5, cat.Level);
        Assert.Equal(new StatBlock(4, 5, 6, 5, 4, 5, 6), cat.Stats.Heritable);
        Assert.Equal(new CatId(26), cat.Personality.Lover);
        Assert.Equal(new CatId(25), cat.Personality.Rival);
        Assert.Equal(56, cat.Campaign.Hp);
        Assert.Equal("Floor1_Large", s.House.Single(h => h.Cat == cat.Id).Room);
    }

    [RealSaveFact(Campaign)]
    public async Task Every_cat_coi_matches_the_pedigree()
    {
        var s = await new SaveFileReader().ReadAsync(RealSaves.Find(Campaign)!);
        foreach (var cat in s.Cats.Values)
        {
            Assert.Equal(s.Pedigree!.Entries[cat.Id].CoefficientOfInbreeding, cat.CoefficientOfInbreeding);
        }
    }

    [RealSaveFact(Campaign)]
    public async Task Reading_never_modifies_the_original()
    {
        var path = RealSaves.Find(Campaign)!;
        var before = (SHA256.HashData(await File.ReadAllBytesAsync(path)), File.GetLastWriteTimeUtc(path));
        var s = await new SaveFileReader().ReadAsync(path);
        var after = (SHA256.HashData(await File.ReadAllBytesAsync(path)), File.GetLastWriteTimeUtc(path));

        Assert.Equal(before.Item1, after.Item1);
        Assert.Equal(before.Item2, after.Item2);
        Assert.Equal(Convert.ToHexString(before.Item1), s.File.Sha256);
        Assert.False(File.Exists(path + "-journal"));
    }

    [RealSaveFact("test00.sav")]
    public async Task Empty_test_slot_reports_warnings_not_errors()
    {
        var s = await new SaveFileReader().ReadAsync(RealSaves.Find("test00.sav")!);
        Assert.Empty(s.Cats);
        Assert.DoesNotContain(s.Issues, i => i.Severity == ParseSeverity.Error);
    }
}

public class WorkingCopyTests
{
    [Fact]
    public async Task Rollback_journal_means_the_game_is_writing_and_no_copy_is_made()
    {
        var dir = Directory.CreateTempSubdirectory("catmanager-test");
        try
        {
            var save = Path.Combine(dir.FullName, "x.sav");
            await File.WriteAllBytesAsync(save, [1, 2, 3]);
            await File.WriteAllBytesAsync(save + "-journal", [0]);
            await Assert.ThrowsAsync<SaveUnstableException>(() => SaveWorkingCopy.CreateAsync(save, attempts: 2, retryDelay: TimeSpan.FromMilliseconds(1)));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Copy_is_identical_and_removed_on_dispose()
    {
        var dir = Directory.CreateTempSubdirectory("catmanager-test");
        try
        {
            var save = Path.Combine(dir.FullName, "x.sav");
            await File.WriteAllBytesAsync(save, [1, 2, 3, 4]);
            string copyDir;
            using (var copy = await SaveWorkingCopy.CreateAsync(save))
            {
                copyDir = copy.Directory;
                Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(copy.DatabasePath));
                Assert.Equal(4, copy.Info.Length);
            }

            Assert.False(Directory.Exists(copyDir));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Missing_file_throws()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(() => SaveWorkingCopy.CreateAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sav")));
    }
}
