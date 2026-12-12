using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Services;

namespace WinStack.Tests;

public sealed class PostgresCheck : IDisposable
{
    private readonly string path = Path.GetTempFileName();
    public void Dispose() => File.Delete(path);

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WS_DISPOSABLE_PG")))
                Skip = "Requires an empty disposable PostgreSQL database.";
        }
    }

    [PostgreSqlFact]
    public async Task OfflineEditsRoundTripAcrossProviders()
    {
        var connection = Environment.GetEnvironmentVariable("WS_DISPOSABLE_PG")!;
        var local = new Storage($"Data Source={path};Pooling=False", null);
        await using var db = local.CreateDbContext();
        await db.Database.MigrateAsync();
        var transfer = new Transfer(local);
        var stacks = new StackService(local,TimeProvider.System);
        var stack = await stacks.CreateAsync("Travel");
        await stacks.SetRollOverPeriodAsync(stack.Id, WinStack.Models.RollOverPeriod.Daily, "Asia/Kolkata");
        var win = await new WinService(local,TimeProvider.System).CreateAsync("Sync this");
        var server = new Storage("", connection);
        await using (var empty = server.CreateDbContext())
            Assert.False(await empty.Database.SqlQueryRaw<bool>("SELECT EXISTS (SELECT FROM pg_tables WHERE schemaname = current_schema()) AS \"Value\"").SingleAsync());
        async Task Sync()
        {
            await using var remote = server.CreateDbContext();
            await remote.Database.MigrateAsync();
            await transfer.SyncAsync(remote);
        }
        await Sync();
        var pgWins = new WinService(server,TimeProvider.System);
        await pgWins.EditAsync(win.Id, "Changed remotely");
        await Sync();
        await Sync();
        Assert.Equal("Changed remotely", Assert.Single((await transfer.ExportAsync()).Wins).Description);
        var pgStacks = new StackService(server,TimeProvider.System);
        Assert.Equal("Travel", (await pgStacks.ReadCurrentAsync()).Name);
        Assert.Equal(2, (await pgStacks.GetStackWindowAsync(0)).Stacks.Count);
        await transfer.RestoreAsync(await new Transfer(server).ExportAsync());
    }
}
