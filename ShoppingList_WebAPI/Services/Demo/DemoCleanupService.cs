namespace ShoppingList_WebAPI.Services.Demo;

// Removes demo users whose session ended without a logout, for example by closing the tab.
public class DemoCleanupService(IServiceScopeFactory scopeFactory, ILogger<DemoCleanupService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await DeleteExpiredAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task DeleteExpiredAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IDemoService>().DeleteExpiredAsync(ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // An unhandled exception would stop the whole app; the next run tries again.
            logger.LogError(exception, "Cleaning up expired demo users failed");
        }
    }
}
