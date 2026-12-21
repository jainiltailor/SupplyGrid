using System.Net;
using System.Net.Http.Json;
using SupplyGrid.Api.Audit;

namespace SupplyGrid.Tests.Database;

public class AuditReadingTests(SqlServerFixture database) : OrderTestBase(database)
{
    private async Task<List<AuditEntryResponse>> AuditAsync(string query = "") =>
        (await Client.GetFromJsonAsync<List<AuditEntryResponse>>($"/audit{query}"))!;

    [Fact]
    public async Task An_orders_history_is_listed_newest_first()
    {
        await StockAsync("MUG-001", 10);
        var order = await PlaceOrderAsync((await ReserveAsync("MUG-001", 1)).Id);
        await PlaceOrderAsync((await ReserveAsync("MUG-001", 2)).Id);
        await Client.PostAsync($"/orders/{order.Id}/confirm", null);

        var entries = await AuditAsync($"?orderId={order.Id}");

        Assert.Equal(["OrderConfirmed", "OrderPlaced"], entries.Select(e => e.Action));
        Assert.All(entries, e => Assert.Equal(("Test user", order.Id), (e.ActorName, e.OrderId)));
    }

    // An order with two products belongs to the history of both, and of no other product.
    [Fact]
    public async Task A_products_history_includes_the_orders_that_contain_it()
    {
        await StockAsync("MUG-001", 10);
        await StockAsync("BOWL-001", 10);
        await StockAsync("PLATE-001", 10);
        await PlaceOrderAsync((await ReserveAsync("MUG-001", 1)).Id, (await ReserveAsync("BOWL-001", 2)).Id);

        Assert.Equal(["OrderPlaced", "StockReserved", "StockReceived", "ProductCreated"], (await AuditAsync("?productCode=mug-001")).Select(e => e.Action));
        Assert.Equal(["OrderPlaced", "StockReserved", "StockReceived", "ProductCreated"], (await AuditAsync("?productCode=BOWL-001")).Select(e => e.Action));
        Assert.Equal(["StockReceived", "ProductCreated"], (await AuditAsync("?productCode=PLATE-001")).Select(e => e.Action));
    }

    [Fact]
    public async Task Older_entries_are_read_page_by_page()
    {
        foreach (var number in Enumerable.Range(1, 5))
        {
            await CreateProductAsync($"MUG-00{number}");
        }

        var first = await AuditAsync("?limit=2");
        var second = await AuditAsync($"?limit=2&before={first[^1].Id}");
        var third = await AuditAsync($"?limit=2&before={second[^1].Id}");

        Assert.Equal(["MUG-005", "MUG-004", "MUG-003", "MUG-002", "MUG-001"], first.Concat(second).Concat(third).Select(e => e.Details[..7]));
    }

    [Theory]
    [InlineData("?limit=0", "Limit must be 1 to 200.")]
    [InlineData("?limit=201", "Limit must be 1 to 200.")]
    [InlineData("?productCode=nope-1", "No product has code NOPE-1.")]
    public async Task An_invalid_request_is_explained(string query, string message)
    {
        var response = await Client.GetAsync($"/audit{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync());
    }
}
