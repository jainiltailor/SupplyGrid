using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

// Every order change writes exactly one event, in the same transaction, and nothing else writes one.
public class OrderEventTests(SqlServerFixture database) : OrderTestBase(database)
{
    private async Task<OrderResponse> PlacedOrderAsync()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        return await PlaceOrderAsync(reservation.Id);
    }

    private Task<HttpResponseMessage> StepAsync(Guid orderId, string step) =>
        Client.PostAsync($"/orders/{orderId}/{step}", null);

    private Task<List<string>> EventsAsync(Guid orderId) =>
        Database.WithDbAsync(db => db.OrderEvents
            .Where(e => e.OrderId == orderId)
            .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => e.Type.ToString())
            .ToListAsync());

    [Fact]
    public async Task Each_step_of_an_order_writes_one_event()
    {
        var order = await PlacedOrderAsync();
        await StepAsync(order.Id, "confirm");
        await StepAsync(order.Id, "dispatch");

        Assert.Equal(["Placed", "Confirmed", "Dispatched"], await EventsAsync(order.Id));
    }

    [Fact]
    public async Task Cancelling_writes_a_cancelled_event()
    {
        var order = await PlacedOrderAsync();
        await StepAsync(order.Id, "cancel");

        Assert.Equal(["Placed", "Cancelled"], await EventsAsync(order.Id));
    }

    // Repeats and refusals change nothing, so they must not write events either.
    [Fact]
    public async Task Repeated_or_refused_steps_write_no_event()
    {
        var order = await PlacedOrderAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await StepAsync(order.Id, "dispatch")).StatusCode);
        await StepAsync(order.Id, "confirm");
        await StepAsync(order.Id, "confirm");

        Assert.Equal(["Placed", "Confirmed"], await EventsAsync(order.Id));
    }

    [Fact]
    public async Task A_refused_order_writes_no_event()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        await Client.PostAsync($"/reservations/{reservation.Id}/release", null);

        Assert.Equal(HttpStatusCode.Conflict, (await PlaceAsync(reservation.Id)).StatusCode);
        Assert.Equal(0, await Database.WithDbAsync(db => db.OrderEvents.CountAsync()));
    }

    [Fact]
    public async Task A_replayed_order_request_writes_no_second_event()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        var body = new { customerReference = "WEB-1", reservationIds = new[] { reservation.Id } };

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/orders") { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", "retry-me");
            Assert.Equal(HttpStatusCode.Created, (await Client.SendAsync(request)).StatusCode);
        }

        Assert.Equal(["Placed"], await Database.WithDbAsync(db => db.OrderEvents.Select(e => e.Type.ToString()).ToListAsync()));
    }

    [Fact]
    public async Task Simultaneous_dispatches_write_one_event()
    {
        var order = await PlacedOrderAsync();
        await StepAsync(order.Id, "confirm");

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => StepAsync(order.Id, "dispatch")));

        Assert.Equal(["Placed", "Confirmed", "Dispatched"], await EventsAsync(order.Id));
    }
}
