using WinStack.Data;

namespace WinStack.Services;

public sealed class RolloverWorker(Storage storage, TimeProvider clock, ILogger<RolloverWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var db = storage.CreateDbContext();
                db.AllOwners = true;
                await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                await StackService.EnsureCurrentVersionAsync(db, clock.GetUtcNow().UtcDateTime);
                await transaction.CommitAsync(stoppingToken);
            }
            catch (Exception error)
            {
                log.LogError(error, "Rollover failed. Retrying next minute.");
            }
        }
    }
}
