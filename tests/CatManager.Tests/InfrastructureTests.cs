using CatManager.Core.Abstractions;
using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Infrastructure;

namespace CatManager.Tests;

public sealed class InfrastructureTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"catmanager-test-{Guid.NewGuid():N}");

    public InfrastructureTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Metadata_round_trips_per_save_key()
    {
        using var store = new SqliteUserMetadataStore(Path.Combine(_dir, "u.db"));
        await store.SaveAsync("acct/slot1.sav", new CatUserMetadata(new CatId(5), "good tank", ["Breeder", " breeder ", "Tank"], true, default));
        await store.SaveAsync("acct/slot2.sav", new CatUserMetadata(new CatId(5), "other", [], false, default));

        var slot1 = await store.LoadAsync("acct/slot1.sav");
        var m = slot1[new CatId(5)];
        Assert.Equal("good tank", m.Note);
        Assert.Equal(["Breeder", "Tank"], m.Tags);
        Assert.True(m.IsFavorite);
        Assert.Equal("other", (await store.LoadAsync("acct/slot2.sav"))[new CatId(5)].Note);
    }

    [Fact]
    public async Task Clearing_all_metadata_removes_the_row()
    {
        using var store = new SqliteUserMetadataStore(Path.Combine(_dir, "u.db"));
        await store.SaveAsync("k", new CatUserMetadata(new CatId(1), "x", [], false, default));
        await store.SaveAsync("k", CatUserMetadata.Empty(new CatId(1)));
        Assert.Empty(await store.LoadAsync("k"));
    }

    [Fact]
    public async Task Teams_are_kept_once_per_campaign_beside_the_notes()
    {
        var path = Path.Combine(_dir, "u.db");
        using var notes = new SqliteUserMetadataStore(path);
        await notes.SaveAsync("k", new CatUserMetadata(new CatId(1), "x", [], false, default));
        TeamSighting Team(string? name, long? day, ulong entropy = ulong.MaxValue) => new(name, [(new CatId(2), entropy), (new CatId(1), 7)], day);

        var store = new SqliteTeamStore(path);
        await store.AddAsync("k", [Team("The Robots", 12), Team(null, 11), Team("No day", null)]);
        await store.AddAsync("k", [Team("The Robots", 10), Team("The Robots", 15), Team("The Robots", null), Team("The Robots", 20, 5)]);
        await store.AddAsync("other", [Team("Elsewhere", 1)]);

        var kept = await new SqliteTeamStore(path).LoadAsync("k");
        Assert.Equal([("No day", null), ("The Robots", 10L), (null, 11L), ("The Robots", 20L)], kept.Select(t => (t.Name, t.Day)));
        Assert.Equal([(new CatId(2), ulong.MaxValue), (new CatId(1), 7UL)], kept[1].Cats);
        Assert.Equal("x", (await notes.LoadAsync("k"))[new CatId(1)].Note);
    }

    [Fact]
    public void Settings_round_trip_including_filter_presets()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        Assert.Equal(AppTheme.Dark, store.Load().Theme);
        var criteria = new CatFilterCriteria
        {
            NameContains = "ab",
            Classes = new HashSet<string> { "Tank" },
            Statuses = new HashSet<CatStatus> { CatStatus.InHouse },
            MinBaseStats = new Dictionary<StatKind, int> { [StatKind.Constitution] = 6 },
            Relation = new CatRelationFilter(RelationKind.AncestorOf, new CatId(7)),
        };
        store.Save(new AppSettings { Theme = AppTheme.Light, HiddenColumns = ["Age"], FilterPresets = [new FilterPreset("Tanks", criteria)] });

        var loaded = store.Load();
        Assert.Equal(AppTheme.Light, loaded.Theme);
        Assert.Equal(["Age"], loaded.HiddenColumns);
        var c = loaded.FilterPresets.Single().Criteria;
        Assert.Equal("ab", c.NameContains);
        Assert.Contains("Tank", c.Classes!);
        Assert.Contains(CatStatus.InHouse, c.Statuses!);
        Assert.Equal(6, c.MinBaseStats![StatKind.Constitution]);
        Assert.Equal(new CatRelationFilter(RelationKind.AncestorOf, new CatId(7)), c.Relation);
    }

    [Fact]
    public void Broken_settings_fall_back_to_defaults_and_are_kept_aside()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ not json");
        Assert.Equal(AppTheme.Dark, new SettingsStore(path).Load().Theme);
        Assert.True(File.Exists(path + ".broken"));
    }

    [Theory]
    [InlineData(@"C:\Users\x\AppData\Roaming\Glaiel Games\Mewgenics\7656\saves\steamcampaign01.sav", "7656/steamcampaign01.sav")]
    [InlineData(@"C:\Users\x\AppData\Roaming\Glaiel Games\Mewgenics\7656\saves\backups\steamcampaign01_2026-12-15_20-49.savbackup", "7656/steamcampaign01.sav")]
    public void Save_key_identifies_campaign_slot(string path, string expected) => Assert.Equal(expected, AppPaths.SaveKey(path));

    [Fact]
    public void Save_key_falls_back_to_full_path() =>
        Assert.Equal(Path.GetFullPath(@"D:\copies\my.sav").ToLowerInvariant(), AppPaths.SaveKey(@"D:\copies\my.sav"));
}
