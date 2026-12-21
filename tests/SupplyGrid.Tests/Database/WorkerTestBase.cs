using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

// Helpers for background worker tests: orders with events, and workers whose clock the test controls.
public abstract class WorkerTestBase(SqlServerFixture database) : OrderTestBase(database)
{
    protected ManualClock Clock { get; } = new();

    protected async Task<OrderResponse> PlacedOrderAsync()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        return await PlaceOrderAsync(reservation.Id);
    }

    // Each call is a separate worker with its own database connection.
    protected Task<T> AsWorkerAsync<T>(Func<OrderEventProcessor, Task<T>> work) =>
        Database.WithDbAsync(db => work(ProcessorFor(db)));

    protected Task<int> ProcessAsync() => AsWorkerAsync(worker => worker.ProcessWaitingAsync(CancellationToken.None));

    protected async Task<List<OrderNotificationResponse>> NotificationsAsync(Guid orderId) =>
        (await Client.GetFromJsonAsync<List<OrderNotificationResponse>>($"/orders/{orderId}/notifications"))!;

    protected Task<OrderEvent> SingleEventAsync() =>
        Database.WithDbAsync(db => db.OrderEvents.AsNoTracking().SingleAsync());

    private OrderEventProcessor ProcessorFor(SupplyGridDbContext db) =>
        new(db, Clock, NullLogger<OrderEventProcessor>.Instance);

    protected sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan time) => now += time;
    }
}
