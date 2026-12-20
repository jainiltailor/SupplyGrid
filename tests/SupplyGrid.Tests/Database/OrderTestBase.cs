using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

// Helpers for order tests: stock, reservations and orders made through the API, as the website would.
public abstract class OrderTestBase(SqlServerFixture database) : DatabaseTestBase(database)
{
    protected async Task StockAsync(string productCode, int quantity)
    {
        await CreateProductAsync(productCode);
        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode, quantity })).EnsureSuccessStatusCode();
    }

    protected async Task<ReservationResponse> ReserveAsync(string productCode, int quantity)
    {
        var response = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode, quantity });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ReservationResponse>())!;
    }

    protected Task<HttpResponseMessage> PlaceAsync(params Guid[] reservationIds) =>
        Client.PostAsJsonAsync("/orders", new { customerReference = "WEB-10042", reservationIds });

    protected async Task<OrderResponse> PlaceOrderAsync(params Guid[] reservationIds)
    {
        var response = await PlaceAsync(reservationIds);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OrderResponse>())!;
    }

    protected Task<string> ReservationStatusAsync(Guid id) =>
        Database.WithDbAsync(db => db.Reservations.Where(r => r.Id == id).Select(r => r.Status.ToString()).SingleAsync());

    protected async Task<(int Quantity, int Reserved)> StockOfAsync(string productCode)
    {
        var stock = await Client.GetFromJsonAsync<WarehouseStockResponse>("/warehouses/NTH/stock");
        var line = stock!.Lines.Single(l => l.ProductCode == productCode);
        return (line.Quantity, line.Reserved);
    }
}
