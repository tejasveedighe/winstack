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
