using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

public class CancelOrderTests(SqlServerFixture database) : OrderTestBase(database)
{
    private async Task<OrderResponse> PlacedOrderAsync(int quantity = 3)
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", quantity);
        return await PlaceOrderAsync(reservation.Id);
    }

    private Task<HttpResponseMessage> StepAsync(Guid orderId, string step) =>
        Client.PostAsync($"/orders/{orderId}/{step}", null);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_placed_or_confirmed_order_can_be_cancelled_and_its_stock_comes_back(bool confirmFirst)
    {
        var order = await PlacedOrderAsync(3);
        if (confirmFirst)
        {
            await StepAsync(order.Id, "confirm");
        }

        var response = await StepAsync(order.Id, "cancel");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = (await response.Content.ReadFromJsonAsync<OrderResponse>())!;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.NotNull(cancelled.CancelledAt);
        Assert.Equal((10, 0), await StockOfAsync("MUG-001"));
        Assert.Equal("Released", await ReservationStatusAsync(order.Lines[0].ReservationId));
    }

    [Fact]
    public async Task A_dispatched_order_cannot_be_cancelled()
    {
        var order = await PlacedOrderAsync(3);
        await StepAsync(order.Id, "confirm");
        await StepAsync(order.Id, "dispatch");

        var response = await StepAsync(order.Id, "cancel");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("The order is Dispatched, so it cannot be cancelled.", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
        Assert.Equal((7, 0), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task A_cancelled_order_cannot_be_confirmed_or_dispatched()
    {
        var order = await PlacedOrderAsync(3);
        await StepAsync(order.Id, "cancel");

        Assert.Equal(HttpStatusCode.Conflict, (await StepAsync(order.Id, "confirm")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await StepAsync(order.Id, "dispatch")).StatusCode);
        Assert.Equal((10, 0), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task Cancelling_twice_gives_the_stock_back_once()
    {
        var order = await PlacedOrderAsync(3);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => StepAsync(order.Id, "cancel")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal((10, 0), await StockOfAsync("MUG-001"));
    }

    // A customer cancels while staff press Dispatch: exactly one wins, and the stock matches whichever it was.
    [Fact]
    public async Task A_cancel_and_a_dispatch_at_the_same_moment_cannot_both_win()
    {
        for (var round = 0; round < 10; round++)
        {
            await Database.ResetAsync();
            var order = await PlacedOrderAsync(3);
            await StepAsync(order.Id, "confirm");

            var results = await Task.WhenAll(StepAsync(order.Id, "cancel"), StepAsync(order.Id, "dispatch"));
            var final = (await Client.GetFromJsonAsync<OrderResponse>($"/orders/{order.Id}"))!;

            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal(final.Status == "Cancelled" ? (10, 0) : (7, 0), await StockOfAsync("MUG-001"));
        }
    }

    [Fact]
    public async Task Cancelling_an_unknown_order_returns_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await StepAsync(Guid.CreateVersion7(), "cancel")).StatusCode);
    }
}
