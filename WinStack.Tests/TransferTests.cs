using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Services;

namespace WinStack.Tests;

public sealed class TransferTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory().FullName;

    private async Task<Storage> Open(string name)
    {
        var storage = new Storage($"Data Source={Path.Combine(directory, name)};Pooling=False", null);
        await using var db = storage.CreateDbContext();
        await db.Database.MigrateAsync();
        return storage;
    }

    [Fact]
    public async Task SharedDatabaseIsolatesQueriesEditsAndRestore()
    {
        var storage = await Open("shared");
        var alice = storage.ForUser("alice");
        var bob = storage.ForUser("bob");
        var stacks = new StackService(alice, TimeProvider.System);
        var first = await stacks.CreateAsync("Private");
        var other = new StackService(bob, TimeProvider.System);
        await other.CreateAsync("Other");
        var wins = new WinService(alice, TimeProvider.System);
        var privateWin = await wins.CreateAsync("Private win");
        var preset = await wins.CreateRegularWinAsync("Private preset");
        var theirs = new WinService(bob, TimeProvider.System);
        await theirs.CreateAsync("Other win");

        Assert.Null(await other.GetVersionsWindowAsync(first.Id));
        Assert.Equal("Other", Assert.Single((await other.GetStackWindowAsync(0)).Stacks).Name);
        Assert.Empty((await theirs.ReadAsync(10, first.ActiveStackVersionId)).Wins);
        Assert.False(await theirs.EditAsync(privateWin.Id, "Changed"));
        Assert.False(await theirs.DeleteAsync(privateWin.Id));
        await theirs.DeleteRegularWinAsync(preset.Id);
        Assert.Empty(await theirs.ReadRegularWinsAsync());
        Assert.Single((await new Statistics(bob).ReadAsync(null, TimeZoneInfo.Utc)).Timeline);

        var transfer = new Transfer(bob);
        var backup = await transfer.ExportAsync();
        Assert.Equal("Other win", Assert.Single(backup.Wins).Description);
        Assert.Empty(backup.RegularWins);
        await transfer.RestoreAsync(backup);
        Assert.Equal("Private win", Assert.Single((await wins.ReadAsync(10)).Wins).Description);
        Assert.Single(await wins.ReadRegularWinsAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => transfer.SnapshotAsync());
    }

    [Fact]
    public async Task BackupRestoresHistoryAndRejectsBrokenLinks()
    {
        var storage = await Open("local");
        var transfer = new Transfer(storage);
        var wins = new WinService(storage, TimeProvider.System);
        await wins.CreateRegularWinAsync("Habit");
        var win = await wins.CreateAsync("Read", "Blue");
        var json = JsonSerializer.Serialize(await transfer.ExportAsync());
        await wins.DeleteAsync(win.Id);
        var data = JsonSerializer.Deserialize<Archive>(json)!;
        await transfer.RestoreAsync(data);
        Assert.Equal(win.Id, Assert.Single((await wins.ReadAsync(10)).Wins).Id);
        Assert.Single(await wins.ReadRegularWinsAsync());
        data.Wins.Single().StackVersionId = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidDataException>(() => transfer.RestoreAsync(data));
        Assert.Equal(1, (await wins.ReadAsync(10)).Total);
        await File.WriteAllBytesAsync(Path.Combine(directory, "copy"), await transfer.SnapshotAsync());
        Assert.Single((await new Transfer(await Open("copy")).ExportAsync()).Wins);
    }

    [Fact]
    public async Task OfflineUpdatesAndTombstonesConvergeOnRetry()
    {
        var a = await Open("one");
        var b = await Open("two");
        var transfer = new Transfer(a);
        var local = new WinService(a, TimeProvider.System);
        var remote = new WinService(b, TimeProvider.System);
        var win = await local.CreateAsync("Original");
        var preset = await local.CreateRegularWinAsync("Habit");
        async Task Sync()
        {
            await using var db = b.CreateDbContext();
            await transfer.SyncAsync(db);
        }
        await Sync();
        await local.EditAsync(win.Id, "Earlier");
        await Task.Delay(20);
        await remote.EditAsync(win.Id, "Latest");
        await remote.DeleteRegularWinAsync(preset.Id);
        await local.CreateAsync("Offline");
        await Sync();
        await Sync();
        var result = await transfer.ExportAsync();
        Assert.Equal(2, result.Wins.Count);
        Assert.Equal("Latest", result.Wins.Single(w => w.Id == win.Id).Description);
        Assert.True(result.RegularWins.Single().Deleted);
        Assert.Empty(await local.ReadRegularWinsAsync());
        Assert.Equal(2, (await remote.ReadAsync(10)).Total);
    }

    public void Dispose() => Directory.Delete(directory, true);
}
