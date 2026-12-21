using System.Net;
using System.Text.Json;

namespace SupplyGrid.Tests.Docs;

public class ApiDocsTests(TestApiFactory factory)
    : IClassFixture<TestApiFactory>
{
    // /health is left out on purpose: it is for monitoring tools, not for people using the API.
    [Fact]
    public async Task The_OpenAPI_description_lists_every_endpoint()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).Order();
        Assert.Equal(
            [
                "/audit",
                "/orders",
                "/orders/{id}",
                "/orders/{id}/cancel",
                "/orders/{id}/confirm",
                "/orders/{id}/dispatch",
                "/orders/{id}/notifications",
                "/products",
                "/products/{id}",
                "/products/{productId}/stock",
                "/reservations",
                "/reservations/{id}",
                "/reservations/{id}/release",
                "/warehouses",
                "/warehouses/{warehouseCode}/stock",
            ],
            paths);
    }

    [Fact]
    public async Task Creating_a_product_is_documented_with_its_error_responses()
    {
        var client = factory.CreateClient();

        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var post = document.RootElement.GetProperty("paths").GetProperty("/products").GetProperty("post");

        Assert.Equal("Create a product", post.GetProperty("summary").GetString());
        var statusCodes = post.GetProperty("responses").EnumerateObject().Select(r => r.Name).Order();
        Assert.Equal(["201", "400"], statusCodes.Where(code => code is "201" or "400"));
    }

    [Fact]
    public async Task The_interactive_docs_page_loads()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/scalar");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
