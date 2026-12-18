using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Tests.Database;

public class ProductDatabaseTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task A_created_product_can_be_read_back_and_listed()
    {
        var response = await Client.PostAsJsonAsync("/products", new { code = " mug-001 ", name = " Stoneware mug ", price = 12.50m });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.Equal(new ProductResponse(created!.Id, "MUG-001", "Stoneware mug", 12.50m), created);
        Assert.Equal($"/products/{created.Id}", response.Headers.Location?.ToString());

        Assert.Equal(created, await Client.GetFromJsonAsync<ProductResponse>($"/products/{created.Id}"));
        Assert.Equal([created], await Client.GetFromJsonAsync<List<ProductResponse>>("/products"));
    }

    [Fact]
    public async Task An_unknown_product_returns_404()
    {
        var response = await Client.GetAsync($"/products/{Guid.CreateVersion7()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("MUG-001")]
    [InlineData(" mug-001 ")]
    public async Task A_duplicate_code_is_rejected_with_409(string duplicateCode)
    {
        await CreateProductAsync("MUG-001");

        var response = await Client.PostAsJsonAsync("/products", new { code = duplicateCode, name = "Another mug", price = 9m });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("The product code is already in use.", problem!.Title);
        Assert.Equal(1, await Database.WithDbAsync(db => db.Products.CountAsync()));
    }

    [Fact]
    public async Task Simultaneous_requests_for_one_code_save_exactly_one_product()
    {
        var requests = Enumerable.Range(1, 20)
            .Select(i => Client.PostAsJsonAsync("/products", new { code = "BOWL-001", name = $"Bowl {i}", price = 8m }));

        var responses = await Task.WhenAll(requests);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await Database.WithDbAsync(db => db.Products.CountAsync()));
    }

    [Fact]
    public async Task The_database_itself_refuses_a_duplicate_code()
    {
        await CreateProductAsync("MUG-001");

        // Goes straight to SQL Server, skipping the API's own check, to prove the unique index works on its own.
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => Database.WithDbAsync(async db =>
        {
            db.Products.Add(new Product("MUG-001", "Sneaky duplicate", 1m));
            return await db.SaveChangesAsync();
        }));

        Assert.True(SupplyGrid.Api.Database.DatabaseErrors.IsUniqueViolation(exception));
    }
}
