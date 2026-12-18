using System.Net.Http.Json;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Tests.Database;

[Collection(SqlServerCollection.Name)]
[Trait("Category", "Database")]
public abstract class DatabaseTestBase(SqlServerFixture database) : IAsyncLifetime
{
    protected SqlServerFixture Database { get; } = database;

    protected HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Database.ResetAsync();
        Client = Database.Api.CreateClient();
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        return Task.CompletedTask;
    }

    protected async Task<ProductResponse> CreateProductAsync(string code, string name = "Test product", decimal price = 10m)
    {
        var response = await Client.PostAsJsonAsync("/products", new { code, name, price });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProductResponse>())!;
    }
}
