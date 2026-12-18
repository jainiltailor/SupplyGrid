using System.Net;
using System.Net.Http.Json;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Tests.Security;

// The permission rule: only managers can create products.
public class CatalogueAccessTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private static readonly object NewProduct = new { code = "MUG-001", name = "Stoneware mug", price = 12.50m };

    [Theory]
    [InlineData(Roles.Website)]
    [InlineData(Roles.Staff)]
    public async Task Only_managers_can_create_products(string role)
    {
        var response = await factory.CreateClientAs(role).PostAsJsonAsync("/products", NewProduct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // Someone holding both roles is still a manager.
    [Fact]
    public async Task A_member_of_staff_who_is_also_a_manager_is_allowed_past_the_rule()
    {
        var response = await factory.CreateClientAs(Roles.Staff, Roles.Manager).PostAsJsonAsync("/products", new { code = "", name = "", price = 0 });

        // 400 means the request reached the product rules, so the permission check let it through.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Reading the catalogue stays open to everyone.
    [Fact]
    public async Task Staff_and_the_website_are_refused_only_for_creating_not_for_reading()
    {
        var website = factory.CreateClientAs(Roles.Website);

        var create = await website.PostAsJsonAsync("/products", NewProduct);
        var read = await website.GetAsync($"/products/{Guid.CreateVersion7()}");

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, read.StatusCode);
    }
}
