using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Database;

// The "not enough stock" rule: a reservation succeeds only if the warehouse has that many available,
// meaning on the shelf and not already reserved for someone else.
public class NotEnoughStockTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task Reserving_more_than_the_warehouse_holds_is_refused_clearly()
    {
        await StockAsync(10);

        var response = await ReserveAsync(11);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Not enough stock.", problem!.Title);
        Assert.Equal("NTH has 10 of MUG-001 available, so 11 cannot be reserved.", problem.Detail);
        await AssertStockAsync(quantity: 10, reserved: 0, reservations: 0);
    }

    [Fact]
    public async Task Stock_already_reserved_for_someone_else_is_not_available()
    {
        await StockAsync(10);
        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(7)).StatusCode);

        var response = await ReserveAsync(4);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("NTH has 3 of MUG-001 available, so 4 cannot be reserved.", problem!.Detail);
        await AssertStockAsync(quantity: 10, reserved: 7, reservations: 1);
    }

    [Fact]
    public async Task Every_last_unit_can_be_reserved_but_no_more()
    {
        await StockAsync(10);

        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(6)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(4)).StatusCode);
        var oneMore = await ReserveAsync(1);

        Assert.Equal(HttpStatusCode.Conflict, oneMore.StatusCode);
        await AssertStockAsync(quantity: 10, reserved: 10, reservations: 2);
    }

    [Fact]
    public async Task Released_stock_can_be_reserved_again()
    {
        await StockAsync(10);
        var first = (await (await ReserveAsync(10)).Content.ReadFromJsonAsync<ReservationResponse>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await ReserveAsync(1)).StatusCode);

        await Client.PostAsync($"/reservations/{first.Id}/release", null);

        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(10)).StatusCode);
        await AssertStockAsync(quantity: 10, reserved: 10, reservations: 2);
    }

    [Fact]
    public async Task New_deliveries_make_more_stock_available()
    {
        await StockAsync(5);
        Assert.Equal(HttpStatusCode.Conflict, (await ReserveAsync(8)).StatusCode);

        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 3 })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Created, (await ReserveAsync(8)).StatusCode);
        await AssertStockAsync(quantity: 8, reserved: 8, reservations: 1);
    }

    private async Task StockAsync(int quantity)
    {
        await CreateProductAsync("MUG-001");
        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity })).EnsureSuccessStatusCode();
    }

    private Task<HttpResponseMessage> ReserveAsync(int quantity) =>
        Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity });

    private async Task AssertStockAsync(int quantity, int reserved, int reservations)
    {
        var level = await Database.WithDbAsync(db => db.StockLevels.AsNoTracking().SingleAsync());
        var count = await Database.WithDbAsync(db => db.Reservations.CountAsync());
        Assert.Equal((quantity, reserved, reservations), (level.Quantity, level.Reserved, count));
    }
}
