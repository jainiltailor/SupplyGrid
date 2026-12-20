using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

public class PlaceOrderTests(SqlServerFixture database) : OrderTestBase(database)
{
    [Fact]
    public async Task An_order_is_placed_from_reservations()
    {
        await StockAsync("MUG-001", 10);
        await StockAsync("BOWL-001", 10);
        var mugs = await ReserveAsync("MUG-001", 2);
        var bowls = await ReserveAsync("BOWL-001", 4);

        var response = await PlaceAsync(mugs.Id, bowls.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = (await response.Content.ReadFromJsonAsync<OrderResponse>())!;
        Assert.Equal(("WEB-10042", "Placed"), (order.CustomerReference, order.Status));
        Assert.Equal($"/orders/{order.Id}", response.Headers.Location?.ToString());
        Assert.Equal(
            [("MUG-001", 2), ("BOWL-001", 4)],
            order.Lines.Select(l => (l.ProductCode, l.Quantity)));
        var read = (await Client.GetFromJsonAsync<OrderResponse>($"/orders/{order.Id}"))!;
        Assert.Equal(order with { Lines = [] }, read with { Lines = [] });
        Assert.Equal(order.Lines, read.Lines);
    }

    [Fact]
    public async Task Ordered_reservations_keep_their_stock_and_no_longer_expire()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        await PlaceOrderAsync(reservation.Id);

        var expired = await Database.WithDbAsync(db =>
            ReservationRelease.ReleaseExpiredAsync(db, reservation.ExpiresAt.AddDays(1), CancellationToken.None));

        Assert.Equal(0, expired);
        Assert.Equal("Ordered", await ReservationStatusAsync(reservation.Id));
        Assert.Equal((10, 3), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task An_ordered_reservation_cannot_be_released_on_its_own()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        await PlaceOrderAsync(reservation.Id);

        var response = await Client.PostAsync($"/reservations/{reservation.Id}/release", null);

        Assert.Equal("Ordered", (await response.Content.ReadFromJsonAsync<ReservationResponse>())!.Status);
        Assert.Equal((10, 3), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task One_unusable_reservation_stops_the_whole_order_and_changes_nothing()
    {
        await StockAsync("MUG-001", 10);
        var good = await ReserveAsync("MUG-001", 2);
        var released = await ReserveAsync("MUG-001", 3);
        await Client.PostAsync($"/reservations/{released.Id}/release", null);

        var response = await PlaceAsync(good.Id, released.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Contains(released.Id.ToString(), problem.Detail);
        Assert.Equal("Active", await ReservationStatusAsync(good.Id));
        Assert.Equal(0, await Database.WithDbAsync(db => db.Orders.CountAsync()));
    }

    [Fact]
    public async Task A_reservation_already_in_an_order_cannot_be_ordered_again()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 2);
        await PlaceOrderAsync(reservation.Id);

        var again = await PlaceAsync(reservation.Id);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await Database.WithDbAsync(db => db.Orders.CountAsync()));
    }

    // Two orders racing for the same reservation: exactly one gets it.
    [Fact]
    public async Task Simultaneous_orders_for_one_reservation_create_exactly_one_order()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 2);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PlaceAsync(reservation.Id)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await Database.WithDbAsync(db => db.Orders.CountAsync()));
        Assert.Equal((10, 2), await StockOfAsync("MUG-001"));
    }

    [Fact]
    public async Task An_unknown_reservation_is_rejected_and_an_unknown_order_is_not_found()
    {
        var unknown = Guid.CreateVersion7();

        var response = await PlaceAsync(unknown);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/orders/{Guid.CreateVersion7()}")).StatusCode);
    }
}
