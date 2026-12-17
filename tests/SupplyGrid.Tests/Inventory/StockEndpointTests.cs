using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SupplyGrid.Tests.Inventory;

// A bad delivery is rejected before the database is used, so these run without SQL Server.
// Receiving and viewing stock are tested against a real SQL Server in task 5.
public class StockEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task A_delivery_with_no_product_and_a_negative_quantity_lists_both_problems()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "", quantity = -1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Equal("The stock delivery is not valid.", problem!.Title);
        Assert.Equal(["productCode", "quantity"], problem.Errors.Keys.Order());
    }

    [Fact]
    public async Task A_quantity_that_is_not_a_whole_number_is_rejected()
    {
        var client = factory.CreateClient();
        var body = new StringContent("""{"productCode":"MUG-001","quantity":2.5}""", System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/warehouses/NTH/stock", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
