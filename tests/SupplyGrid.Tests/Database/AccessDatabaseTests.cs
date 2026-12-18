using System.Net;
using System.Net.Http.Json;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Security;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests.Database;

// Who is let in. These reach the database, so each role is seen doing its real job.
public class AccessDatabaseTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task Anyone_can_read_the_product_list_and_health_without_logging_in()
    {
        var product = await CreateProductAsync("MUG-001");
        using var anonymous = Database.Api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/health")).StatusCode);
        Assert.Equal([product], await anonymous.GetFromJsonAsync<List<ProductResponse>>("/products"));
        Assert.Equal(product, await anonymous.GetFromJsonAsync<ProductResponse>($"/products/{product.Id}"));
    }

    [Fact]
    public async Task The_website_can_see_stock_and_reserve_it()
    {
        var product = await CreateProductAsync("MUG-001");
        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 5 })).EnsureSuccessStatusCode();
        using var website = Database.Api.CreateClient().LogInAs(Roles.Website);

        Assert.Equal(HttpStatusCode.OK, (await website.GetAsync("/warehouses")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await website.GetAsync($"/products/{product.Id}/stock")).StatusCode);
        var reserved = await website.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity = 2 });
        Assert.Equal(HttpStatusCode.Created, reserved.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await website.GetAsync(reserved.Headers.Location)).StatusCode);
    }

    [Fact]
    public async Task Staff_can_receive_stock_see_a_warehouse_and_reserve()
    {
        await CreateProductAsync("MUG-001");
        using var staff = Database.Api.CreateClient().LogInAs(Roles.Staff);

        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/warehouses/NTH/stock")).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await staff.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity = 1 })).StatusCode);
    }

    [Fact]
    public async Task A_manager_can_create_a_product_and_staff_cannot()
    {
        using var staff = Database.Api.CreateClient().LogInAs(Roles.Staff);
        using var manager = Database.Api.CreateClient().LogInAs(Roles.Manager);

        var refused = await staff.PostAsJsonAsync("/products", new { code = "MUG-001", name = "Stoneware mug", price = 12.50m });
        var created = await manager.PostAsJsonAsync("/products", new { code = "MUG-001", name = "Stoneware mug", price = 12.50m });

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Single(await Client.GetFromJsonAsync<List<ProductResponse>>("/products") ?? []);
    }
}
