using SupplyGrid.Api.Database;
using SupplyGrid.Api.Monitoring;

namespace SupplyGrid.Api.Orders;

// Looks for waiting order events every two seconds, for as long as the worker runs.
public static class OrderEventWorkerSetup
{
    public static void AddOrderEventWorker(this IServiceCollection services)
    {
        services.AddScoped<OrderEventProcessor>();
        services.AddHostedService<OrderEventWorker>();
    }
}

public sealed class OrderEventWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OrderEventWorker> logger) : BackgroundService
{
    // Starting the app with this switch runs the worker instead of the API.
    public const string Switch = "--worker";

    // Set to true to run the worker inside the API instead of on its own. Azure does this to stay within
    // the free allowance: the API sleeps when nobody uses it, and so does the worker, which is fine because
    // only the API creates order events. Locally, docker compose runs the worker in its own container.
    public const string RunInApiSetting = "Worker:RunInApi";

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(2);

    // The worker is the same app and the same image as the API, but without any web endpoints or login.
    public static async Task RunAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args.Where(arg => arg != Switch).ToArray());
        builder.AddTelemetry("supplygrid-worker");
        builder.Services.AddDatabase(builder.Configuration);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddOrderEventWorker();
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
