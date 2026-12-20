using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

public class OrderFlowTests(SqlServerFixture database) : OrderTestBase(database)
{
    private async Task<OrderResponse> PlacedOrderAsync(int quantity = 3)
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", quantity);
        return await PlaceOrderAsync(reservation.Id);
    }

    private Task<HttpResponseMessage> StepAsync(Guid orderId, string step) =>
        Client.PostAsync($"/orders/{orderId}/{step}", null);

    [Fact]
    public async Task An_order_goes_from_placed_to_confirmed_to_dispatched()
    {
        var order = await PlacedOrderAsync(3);

        var confirmed = await (await StepAsync(order.Id, "confirm")).Content.ReadFromJsonAsync<OrderResponse>();
        var dispatched = await (await StepAsync(order.Id, "dispatch")).Content.ReadFromJsonAsync<OrderResponse>();

        Assert.Equal("Confirmed", confirmed!.Status);
        Assert.NotNull(confirmed.ConfirmedAt);
        Assert.Equal("Dispatched", dispatched!.Status);
        Assert.NotNull(dispatched.DispatchedAt);
        Assert.Equal(confirmed.ConfirmedAt, dispatched.ConfirmedAt);
    }

    // Dispatched items have left the shelf: 10 on the shelf with 3 reserved becomes 7 with none reserved.
    [Fact]
    public async Task Dispatching_takes_the_items_off_the_shelf()
    {
        var order = await PlacedOrderAsync(3);
        Assert.Equal((10, 3), await StockOfAsync("MUG-001"));

        await StepAsync(order.Id, "confirm");
        await StepAsync(order.Id, "dispatch");

        Assert.Equal((7, 0), await StockOfAsync("MUG-001"));
        Assert.Equal("Dispatched", await ReservationStatusAsync(order.Lines[0].ReservationId));
    }

    [Fact]
    public async Task An_order_cannot_be_dispatched_before_it_is_confirmed()
    {
        var order = await PlacedOrderAsync(3);

        var response = await StepAsync(order.Id, "dispatch");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("The order is Placed, so it cannot be dispatched.", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
        Assert.Equal((10, 3), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task A_dispatched_order_cannot_go_back_to_confirmed()
    {
        var order = await PlacedOrderAsync(3);
        await StepAsync(order.Id, "confirm");
        await StepAsync(order.Id, "dispatch");

        var response = await StepAsync(order.Id, "confirm");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // A retry after a lost response must be safe: the step is not made twice.
    [Fact]
    public async Task Repeating_a_step_changes_nothing()
    {
        var order = await PlacedOrderAsync(3);
        var first = await (await StepAsync(order.Id, "confirm")).Content.ReadFromJsonAsync<OrderResponse>();
        var again = await StepAsync(order.Id, "confirm");
        await StepAsync(order.Id, "dispatch");

        var dispatchAgain = await StepAsync(order.Id, "dispatch");

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(first!.ConfirmedAt, (await again.Content.ReadFromJsonAsync<OrderResponse>())!.ConfirmedAt);
        Assert.Equal(HttpStatusCode.OK, dispatchAgain.StatusCode);
        Assert.Equal((7, 0), await StockOfAsync("MUG-001"));
    }

    // Two members of staff press Dispatch at the same moment: the items leave the shelf once.
    [Fact]
    public async Task Simultaneous_dispatches_take_the_items_off_the_shelf_once()
    {
        var order = await PlacedOrderAsync(3);
        await StepAsync(order.Id, "confirm");

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => StepAsync(order.Id, "dispatch")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal((7, 0), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task Steps_on_an_unknown_order_return_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await StepAsync(Guid.CreateVersion7(), "confirm")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await StepAsync(Guid.CreateVersion7(), "dispatch")).StatusCode);
    }
}
