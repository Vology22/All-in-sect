sealed class WeeklyBrsCredits(PlayerStore store, ILogger<WeeklyBrsCredits> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { store.CreditWeekly(); }
            catch (Exception error) { logger.LogError(error, "Could not apply weekly BRS credits."); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
