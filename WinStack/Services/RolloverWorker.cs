namespace WinStack.Services;

public sealed class RolloverWorker(IServiceScopeFactory scopes, ILogger<RolloverWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<StackService>().ApplyRollOverAsync();
            }
            catch (Exception error)
            {
                log.LogError(error, "Rollover failed. Retrying next minute.");
            }
        }
    }
}
