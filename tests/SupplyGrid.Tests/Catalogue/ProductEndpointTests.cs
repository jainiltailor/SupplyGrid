using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SupplyGrid.Tests.Catalogue;

// These cases are rejected before the database is used, so they run without SQL Server.
// Saving products and duplicate codes are tested against a real SQL Server in task 5.
public class ProductEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task An_invalid_product_is_rejected_with_every_problem_listed()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/products", new { code = "a b", name = "", price = -5 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal("The product is not valid.", problem.Title);
        Assert.Equal(["code", "name", "price"], problem.Errors.Keys.Order());
    }

    [Fact]
    public async Task A_product_with_no_fields_is_rejected()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/products", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Equal(["Price is required."], problem!.Errors["price"]);
    }

    [Fact]
    public async Task A_price_that_is_not_a_number_is_rejected_as_a_bad_request()
    {
        var client = factory.CreateClient();
        var body = new StringContent("""{"code":"MUG-001","name":"Mug","price":"cheap"}""", System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/products", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.Contains("valid JSON", problem!.Detail);
    }
}
