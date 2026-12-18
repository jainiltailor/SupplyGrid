using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Database;

public class StockDatabaseTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task Received_stock_shows_in_the_warehouse_and_adds_up()
    {
        await CreateProductAsync("MUG-001", "Stoneware mug");
        await CreateProductAsync("BOWL-001", "Pasta bowl");

        await ReceiveAsync("NTH", "MUG-001", 40);
        var second = await ReceiveAsync("nth", "mug-001", 10);
        await ReceiveAsync("NTH", "BOWL-001", 5);

        Assert.Equal(new ReceiveStockResponse("NTH", "MUG-001", 10, 50), second);

        // This view returned 500 during task 4, because its query could not be turned into SQL.
        var stock = await Client.GetFromJsonAsync<WarehouseStockResponse>("/warehouses/NTH/stock");
        Assert.Equal("NTH", stock!.WarehouseCode);
        Assert.Equal(
            [new StockLineResponse("BOWL-001", "Pasta bowl", 5, 0, 5), new StockLineResponse("MUG-001", "Stoneware mug", 50, 0, 50)],
            stock.Lines);
    }

    [Fact]
    public async Task A_product_shows_every_warehouse_including_empty_ones()
    {
        var mug = await CreateProductAsync("MUG-001");
        await ReceiveAsync("NTH", "MUG-001", 50);
        await ReceiveAsync("STH", "MUG-001", 60);

        var stock = await Client.GetFromJsonAsync<ProductStockResponse>($"/products/{mug.Id}/stock");

        Assert.Equal((110, 0, 110), (stock!.TotalQuantity, stock.TotalReserved, stock.TotalAvailable));
        Assert.Equal(
            [("MID", 0, 0), ("NTH", 50, 50), ("STH", 60, 60)],
            stock.Warehouses.Select(w => (w.WarehouseCode, w.Quantity, w.Available)));
    }

    [Fact]
    public async Task A_delivery_of_an_unknown_product_is_rejected()
    {
        var response = await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "NOPE-1", quantity = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await Database.WithDbAsync(db => db.StockLevels.CountAsync()));
    }

    [Fact]
    public async Task A_delivery_to_an_unknown_warehouse_returns_404()
    {
        await CreateProductAsync("MUG-001");

        var response = await Client.PostAsJsonAsync("/warehouses/XYZ/stock", new { productCode = "MUG-001", quantity = 1 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("UPDATE StockLevels SET Quantity = Quantity - 11")]
    [InlineData("UPDATE StockLevels SET Quantity = -1")]
    public async Task The_database_refuses_to_let_stock_go_below_zero(string sql)
    {
        await CreateProductAsync("MUG-001");
        await ReceiveAsync("NTH", "MUG-001", 10);

        var exception = await Assert.ThrowsAsync<SqlException>(() => Database.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql)));

        Assert.Equal(547, exception.Number);
        Assert.Contains(StockLevelConfiguration.QuantityNeverBelowZero, exception.Message);
        Assert.Equal(10, await Database.WithDbAsync(db => db.StockLevels.Select(s => s.Quantity).SingleAsync()));
    }

    [Theory]
    [InlineData("UPDATE StockLevels SET Reserved = 11")]
    [InlineData("UPDATE StockLevels SET Reserved = -1")]
    [InlineData("UPDATE StockLevels SET Reserved = 5, Quantity = 4")]
    public async Task The_database_refuses_to_reserve_more_than_the_warehouse_holds(string sql)
    {
        await CreateProductAsync("MUG-001");
        await ReceiveAsync("NTH", "MUG-001", 10);

        var exception = await Assert.ThrowsAsync<SqlException>(() => Database.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql)));

        Assert.Equal(547, exception.Number);
        var level = await Database.WithDbAsync(db => db.StockLevels.AsNoTracking().SingleAsync());
        Assert.Equal((10, 0), (level.Quantity, level.Reserved));
    }

    private async Task<ReceiveStockResponse> ReceiveAsync(string warehouseCode, string productCode, int quantity)
    {
        var response = await Client.PostAsJsonAsync($"/warehouses/{warehouseCode}/stock", new { productCode, quantity });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ReceiveStockResponse>())!;
    }
}
