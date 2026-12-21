using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

public class OrderEventProcessorTests(SqlServerFixture database) : WorkerTestBase(database)
{
    [Fact]
    public async Task Each_event_becomes_one_customer_notification()
    {
        var order = await PlacedOrderAsync();
        await Client.PostAsync($"/orders/{order.Id}/confirm", null);
        await Client.PostAsync($"/orders/{order.Id}/dispatch", null);
        Clock.Advance(TimeSpan.FromSeconds(1));

        var finished = await ProcessAsync();

        Assert.Equal(3, finished);
        Assert.Equal(
            [
                ("Placed", "We have received your order WEB-10042."),
                ("Confirmed", "Your order WEB-10042 is confirmed."),
                ("Dispatched", "Your order WEB-10042 has been dispatched."),
            ],
            (await NotificationsAsync(order.Id)).Select(n => (n.Type, n.Message)));
        Assert.Equal(0, await ProcessAsync());
    }

    [Fact]
    public async Task Ten_workers_at_once_handle_every_event_exactly_once()
    {
        var order = await PlacedOrderAsync();
        await Database.WithDbAsync(db =>
        {
            db.OrderEvents.AddRange(Enumerable.Range(0, 14).Select(_ => new OrderEvent(order.Id, OrderEventType.Confirmed, Clock.GetUtcNow())));
            return db.SaveChangesAsync();
        });

        var finished = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => ProcessAsync()));

        Assert.Equal(15, finished.Sum());
        Assert.Equal(15, (await NotificationsAsync(order.Id)).Count);
        Assert.Equal(0, await Database.WithDbAsync(db => db.OrderEvents.CountAsync(e => e.ProcessedAt == null || e.Attempts != 1)));
    }

    // An event for an order that does not exist can never succeed. The others must still be handled.
    [Fact]
    public async Task An_event_that_keeps_failing_is_kept_with_its_error_and_does_not_block_others()
    {
        var missingOrder = Guid.CreateVersion7();
        await Database.WithDbAsync(db =>
        {
            db.OrderEvents.Add(new OrderEvent(missingOrder, OrderEventType.Placed, Clock.GetUtcNow().AddHours(-1)));
            return db.SaveChangesAsync();
        });
        var order = await PlacedOrderAsync();

        var finished = await ProcessAsync();
        for (var retry = 0; retry < 6; retry++)
        {
            Clock.Advance(OrderEventProcessor.LockFor);
            await ProcessAsync();
        }

        Assert.Equal(1, finished);
        Assert.Single(await NotificationsAsync(order.Id));
        var failed = await Database.WithDbAsync(db => db.OrderEvents.AsNoTracking().SingleAsync(e => e.OrderId == missingOrder));
        Assert.Equal(OrderEventProcessor.MaxAttempts, failed.Attempts);
        Assert.Null(failed.ProcessedAt);
        Assert.Equal($"Order {missingOrder} does not exist.", failed.LastError);
    }

    // The real background service, not just the class it uses.
    [Fact]
    public async Task The_running_worker_handles_events_by_itself()
    {
        var order = await PlacedOrderAsync();
        var connectionString = await Database.WithDbAsync(db => Task.FromResult(db.Database.GetConnectionString()));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<SupplyGridDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<OrderEventProcessor>();
        await using var provider = services.BuildServiceProvider();
        using var worker = new OrderEventWorker(
            provider.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger<OrderEventWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        for (var wait = 0; wait < 100 && (await NotificationsAsync(order.Id)).Count == 0; wait++)
        {
            await Task.Delay(100);
        }

        await worker.StopAsync(CancellationToken.None);
        Assert.Single(await NotificationsAsync(order.Id));
    }

    [Fact]
    public async Task Notifications_of_an_unknown_order_return_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/orders/{Guid.CreateVersion7()}/notifications")).StatusCode);
    }
}
