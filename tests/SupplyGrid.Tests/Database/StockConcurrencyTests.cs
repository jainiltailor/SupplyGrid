using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace SupplyGrid.Tests.Database;

// Deliveries that arrive at the same moment must all be counted. If receiving stock read the
// quantity, added in C# and saved it back, two deliveries could both read 50 and both save 52,
// and the warehouse would be short. These tests send many deliveries at once and check the total.
public class StockConcurrencyTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    private const int Deliveries = 30;

    [Fact]
    public async Task Simultaneous_deliveries_are_all_counted()
    {
        await CreateProductAsync("MUG-001");
        (await Client.PostAsJsonAsync("/warehouses/STH/stock", new { productCode = "MUG-001", quantity = 10 })).EnsureSuccessStatusCode();

        var responses = await Task.WhenAll(Enumerable.Range(0, Deliveries).Select(_ =>
            Client.PostAsJsonAsync("/warehouses/STH/stock", new { productCode = "MUG-001", quantity = 2 })));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(10 + (Deliveries * 2), await QuantityAsync("STH", "MUG-001"));
    }

    // The very first delivery has no row to add to yet, so the deliveries race to create it.
    // The key on (warehouse, product) lets one win; the others must add to that row instead.
    [Fact]
    public async Task Simultaneous_first_deliveries_create_one_row_and_count_every_unit()
    {
        await CreateProductAsync("BOWL-001");

        var responses = await Task.WhenAll(Enumerable.Range(0, Deliveries).Select(_ =>
            Client.PostAsJsonAsync("/warehouses/MID/stock", new { productCode = "BOWL-001", quantity = 1 })));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(Deliveries, await QuantityAsync("MID", "BOWL-001"));
        Assert.Equal(1, await Database.WithDbAsync(db => db.StockLevels.CountAsync()));
    }

    private Task<int> QuantityAsync(string warehouseCode, string productCode) =>
        Database.WithDbAsync(db => (
            from stock in db.StockLevels
            join warehouse in db.Warehouses on stock.WarehouseId equals warehouse.Id
            join product in db.Products on stock.ProductId equals product.Id
            where warehouse.Code == warehouseCode && product.Code == productCode
            select stock.Quantity).SingleAsync());
}
