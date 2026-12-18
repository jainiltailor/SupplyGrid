using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Database;

public class ReservationDatabaseTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task A_reservation_holds_stock_so_it_is_no_longer_available()
    {
        await StockAsync("MUG-001", 10);

        var response = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = " nth ", productCode = "mug-001", quantity = 3 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var reservation = (await response.Content.ReadFromJsonAsync<ReservationResponse>())!;
        Assert.Equal(("NTH", "MUG-001", 3, "Active"), (reservation.WarehouseCode, reservation.ProductCode, reservation.Quantity, reservation.Status));
        Assert.Null(reservation.ReleasedAt);
        Assert.Equal(TimeSpan.FromMinutes(15), reservation.ExpiresAt - reservation.CreatedAt);
        Assert.Equal($"/reservations/{reservation.Id}", response.Headers.Location?.ToString());
        Assert.Equal(reservation, await Client.GetFromJsonAsync<ReservationResponse>($"/reservations/{reservation.Id}"));

        var line = await StockLineAsync("MUG-001");
        Assert.Equal((10, 3, 7), (line.Quantity, line.Reserved, line.Available));
    }

    [Fact]
    public async Task Releasing_a_reservation_makes_the_stock_available_again()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 4);

        var response = await Client.PostAsync($"/reservations/{reservation.Id}/release", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var released = (await response.Content.ReadFromJsonAsync<ReservationResponse>())!;
        Assert.Equal("Released", released.Status);
        Assert.NotNull(released.ReleasedAt);

        var line = await StockLineAsync("MUG-001");
        Assert.Equal((10, 0, 10), (line.Quantity, line.Reserved, line.Available));
    }

    [Fact]
    public async Task Releasing_twice_gives_the_stock_back_only_once()
    {
        await StockAsync("MUG-001", 10);
        var first = await ReserveAsync("MUG-001", 4);
        await ReserveAsync("MUG-001", 5);

        var once = await (await Client.PostAsync($"/reservations/{first.Id}/release", null)).Content.ReadFromJsonAsync<ReservationResponse>();
        var twice = await Client.PostAsync($"/reservations/{first.Id}/release", null);

        Assert.Equal(HttpStatusCode.OK, twice.StatusCode);
        Assert.Equal(once, await twice.Content.ReadFromJsonAsync<ReservationResponse>());
        Assert.Equal(5, (await StockLineAsync("MUG-001")).Reserved);
    }

    [Fact]
    public async Task Simultaneous_releases_of_one_reservation_give_the_stock_back_once()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 4);
        await ReserveAsync("MUG-001", 5);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            Client.PostAsync($"/reservations/{reservation.Id}/release", null)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(5, (await StockLineAsync("MUG-001")).Reserved);
    }

    [Fact]
    public async Task The_reserved_count_always_equals_the_active_reservations()
    {
        await StockAsync("MUG-001", 50);
        var reservations = new List<ReservationResponse>();
        foreach (var quantity in new[] { 5, 8, 2, 10 })
        {
            reservations.Add(await ReserveAsync("MUG-001", quantity));
        }

        await Client.PostAsync($"/reservations/{reservations[1].Id}/release", null);

        var active = await Database.WithDbAsync(db =>
            db.Reservations.Where(r => r.Status == ReservationStatus.Active).SumAsync(r => r.Quantity));
        Assert.Equal(17, active);
        Assert.Equal(17, (await StockLineAsync("MUG-001")).Reserved);
    }

    [Fact]
    public async Task A_product_never_stocked_in_the_warehouse_cannot_be_reserved()
    {
        await CreateProductAsync("MUG-001");

        var response = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "MID", productCode = "MUG-001", quantity = 1 });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Not enough stock.", problem!.Title);
        Assert.Equal("MID has 0 of MUG-001 available, so 1 cannot be reserved.", problem.Detail);
        Assert.Equal(0, await Database.WithDbAsync(db => db.Reservations.CountAsync()));
    }

    [Fact]
    public async Task An_unknown_warehouse_returns_404_and_an_unknown_product_returns_400()
    {
        await StockAsync("MUG-001", 10);

        var unknownWarehouse = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "XYZ", productCode = "MUG-001", quantity = 1 });
        var unknownProduct = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "NOPE-1", quantity = 1 });

        Assert.Equal(HttpStatusCode.NotFound, unknownWarehouse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownProduct.StatusCode);
        Assert.Equal(0, (await StockLineAsync("MUG-001")).Reserved);
    }

    [Fact]
    public async Task An_unknown_reservation_returns_404()
    {
        var id = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/reservations/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.PostAsync($"/reservations/{id}/release", null)).StatusCode);
    }

    private async Task StockAsync(string productCode, int quantity)
    {
        await CreateProductAsync(productCode);
        var response = await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode, quantity });
        response.EnsureSuccessStatusCode();
    }

    private async Task<ReservationResponse> ReserveAsync(string productCode, int quantity)
    {
        var response = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode, quantity });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ReservationResponse>())!;
    }

    private async Task<StockLineResponse> StockLineAsync(string productCode)
    {
        var stock = await Client.GetFromJsonAsync<WarehouseStockResponse>("/warehouses/NTH/stock");
        return stock!.Lines.Single(l => l.ProductCode == productCode);
    }
}
