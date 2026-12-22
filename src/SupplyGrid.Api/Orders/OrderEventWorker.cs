using SupplyGrid.Api.Database;
using SupplyGrid.Api.Monitoring;

namespace SupplyGrid.Api.Orders;

// Looks for waiting order events every two seconds, for as long as the worker runs.
public sealed class OrderEventWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OrderEventWorker> logger) : BackgroundService
{
    // Starting the app with this switch runs the worker instead of the API.
    public const string Switch = "--worker";

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(2);

    // The worker is the same app and the same image as the API, but without any web endpoints or login.
    public static async Task RunAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args.Where(arg => arg != Switch).ToArray());
        builder.AddTelemetry("supplygrid-worker");
        builder.Services.AddDatabase(builder.Configuration);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<OrderEventProcessor>();
        builder.Services.AddHostedService<OrderEventWorker>();
        await builder.Build().RunAsync();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Order event worker started");
        try
        {
            while (true)
            {
                await ProcessAllWaitingAsync(stoppingToken);
                await Task.Delay(CheckEvery, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Asked to stop. An event that was not finished is taken over when its lock runs out.
        }
    }

    private async Task ProcessAllWaitingAsync(CancellationToken stoppingToken)
    {
        try
        {
            int finished;
            do
            {
                await using var scope = scopes.CreateAsyncScope();
                finished = await scope.ServiceProvider.GetRequiredService<OrderEventProcessor>().ProcessWaitingAsync(stoppingToken);
                if (finished > 0)
                {
                    logger.LogInformation("Processed {Count} order events", finished);
                }
            }
            while (finished > 0);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // The database may be restarting, or its tables may not exist yet. The events are still waiting.
            logger.LogError(exception, "Could not process order events. Trying again shortly.");
        }
    }
}
