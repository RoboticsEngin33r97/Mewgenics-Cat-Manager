using CatManager.SaveParser;

namespace CatManager.Parser.Tests;

/// <summary>The -wal file must be checked like the database: a WAL that changes while it is copied is not accepted.</summary>
public sealed class WorkingCopyWalTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("catmanager-wal");

    public void Dispose()
    {
        SaveWorkingCopy.AfterReadForTests = null;
        _dir.Delete(recursive: true);
    }

    private string Save(byte[]? wal)
    {
        var save = Path.Combine(_dir.FullName, "x.sav");
        File.WriteAllBytes(save, [1, 2, 3, 4]);
        if (wal is not null)
        {
            File.WriteAllBytes(save + "-wal", wal);
        }

        return save;
    }

    [Fact]
    public async Task A_stable_wal_is_copied_with_the_database()
    {
        var save = Save([9, 8, 7]);
        using var copy = await SaveWorkingCopy.CreateAsync(save);
        Assert.True(copy.HasWal);
        Assert.Equal([9, 8, 7], await File.ReadAllBytesAsync(copy.DatabasePath + "-wal"));
    }

    [Fact]
    public async Task A_wal_written_during_the_copy_is_rejected()
    {
        var save = Save([9, 8, 7]);
        SaveWorkingCopy.AfterReadForTests = async p =>
        {
            await File.AppendAllBytesAsync(p + "-wal", [6, 5]);
            File.SetLastWriteTimeUtc(p + "-wal", DateTime.UtcNow.AddSeconds(5));
        };

        await Assert.ThrowsAsync<SaveUnstableException>(() => SaveWorkingCopy.CreateAsync(save, attempts: 2, retryDelay: TimeSpan.FromMilliseconds(1)));
    }

    [Fact]
    public async Task A_wal_rewritten_to_the_same_length_is_rejected()
    {
        var save = Save([9, 8, 7]);
        SaveWorkingCopy.AfterReadForTests = async p =>
        {
            await File.WriteAllBytesAsync(p + "-wal", [1, 1, 1]);
            File.SetLastWriteTimeUtc(p + "-wal", DateTime.UtcNow.AddSeconds(5));
        };

        await Assert.ThrowsAsync<SaveUnstableException>(() => SaveWorkingCopy.CreateAsync(save, attempts: 2, retryDelay: TimeSpan.FromMilliseconds(1)));
    }

    [Fact]
    public async Task A_wal_that_appears_or_vanishes_during_the_copy_is_rejected()
    {
        var save = Save(null);
        SaveWorkingCopy.AfterReadForTests = p => File.WriteAllBytesAsync(p + "-wal", [1]);
        await Assert.ThrowsAsync<SaveUnstableException>(() => SaveWorkingCopy.CreateAsync(save, attempts: 1, retryDelay: TimeSpan.Zero));

        SaveWorkingCopy.AfterReadForTests = p =>
        {
            File.Delete(p + "-wal");
            return Task.CompletedTask;
        };
        await Assert.ThrowsAsync<SaveUnstableException>(() => SaveWorkingCopy.CreateAsync(save, attempts: 1, retryDelay: TimeSpan.Zero));
    }

    [Fact]
    public async Task A_journal_that_appears_during_the_copy_is_rejected()
    {
        var save = Save(null);
        SaveWorkingCopy.AfterReadForTests = p => File.WriteAllBytesAsync(p + "-journal", [0]);
        await Assert.ThrowsAsync<SaveUnstableException>(() => SaveWorkingCopy.CreateAsync(save, attempts: 1, retryDelay: TimeSpan.Zero));
    }

    [Fact]
    public async Task The_copy_succeeds_once_the_wal_settles()
    {
        var save = Save([9, 8, 7]);
        var writes = 0;
        SaveWorkingCopy.AfterReadForTests = async p =>
        {
            if (writes++ == 0)
            {
                await File.AppendAllBytesAsync(p + "-wal", [6]);
                File.SetLastWriteTimeUtc(p + "-wal", DateTime.UtcNow.AddSeconds(5));
            }
        };

        using var copy = await SaveWorkingCopy.CreateAsync(save, attempts: 3, retryDelay: TimeSpan.FromMilliseconds(1));
        Assert.Equal([9, 8, 7, 6], await File.ReadAllBytesAsync(copy.DatabasePath + "-wal"));
    }

    [Fact]
    public void Read_lengths_must_match_the_file_states()
    {
        var t = DateTime.UtcNow;
        var main = new SaveWorkingCopy.FileState(true, 4, t);
        var wal = new SaveWorkingCopy.FileState(true, 3, t);
        var state = new SaveWorkingCopy.SaveState(main, wal, default);

        Assert.True(SaveWorkingCopy.IsStable(state, state, 4, 3));
        Assert.False(SaveWorkingCopy.IsStable(state, state, 4, 2));   // the WAL read short
        Assert.False(SaveWorkingCopy.IsStable(state, state, 4, null)); // the WAL could not be read
        Assert.False(SaveWorkingCopy.IsStable(state, state, 3, 3));   // the database read short
        Assert.False(SaveWorkingCopy.IsStable(state, state with { Wal = wal with { LastWriteUtc = t.AddTicks(1) } }, 4, 3));
    }
}
