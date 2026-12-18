using Microsoft.Extensions.Options;
using SupplyGrid.Api.Database;

namespace SupplyGrid.Api.Inventory;

// Runs in the background for as long as the API runs. Every CheckEvery it releases the reservations
// whose time has run out, so stock nobody confirmed becomes available again without anyone doing it.
public sealed class ReservationExpiryService(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<ReservationOptions> options,
    ILogger<ReservationExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CheckEvery, clock);

        while (await WaitForNextCheck(timer, stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<SupplyGridDbContext>();

                var released = await ReservationRelease.ReleaseExpiredAsync(db, clock.GetUtcNow(), stoppingToken);
                if (released > 0)
                {
                    logger.LogInformation("Released {Count} expired reservations", released);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // A failed check, for example while the database restarts, must not stop the service.
                // The same reservations are still expired at the next check, so nothing is missed.
                logger.LogError(exception, "Could not release expired reservations. Trying again at the next check.");
            }
        }
    }

    private static async Task<bool> WaitForNextCheck(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
