using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupplyGrid.Api.Database;
using SupplyGrid.Tests.Security;
using Testcontainers.MsSql;

namespace SupplyGrid.Tests.Database;

// Starts one real SQL Server in Docker for all database tests, runs the API against it,
// and removes the container when the tests finish. Needs Docker to be running.
public sealed class SqlServerFixture : IAsyncLifetime
{
    // The same image Docker Compose uses, so tests and local runs behave the same way.
    private readonly MsSqlContainer container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public ApiFactory Api { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await container.StartAsync();

        var connectionString = new SqlConnectionStringBuilder(container.GetConnectionString())
        {
            InitialCatalog = "SupplyGridTests",
        }.ConnectionString;

        Api = new ApiFactory(connectionString);

        // Creating the first client starts the API, which applies every migration to the empty database.
        Api.CreateClient().Dispose();
    }

    public async Task DisposeAsync()
    {
        await Api.DisposeAsync();
        await container.DisposeAsync();
    }

    // Empties the tables each test writes to, children first. The three warehouses stay, because the migration created them.
    // The audit log refuses DELETE, so it is emptied with TRUNCATE, which its trigger does not see.
    public async Task ResetAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SupplyGridDbContext>();
        await db.Database.ExecuteSqlRawAsync("TRUNCATE TABLE AuditEntries; DELETE FROM OrderNotifications; DELETE FROM OrderEvents; DELETE FROM IdempotencyKeys; DELETE FROM OrderLines; DELETE FROM Orders; DELETE FROM Reservations; DELETE FROM StockLevels; DELETE FROM Products;");
    }

    public async Task<T> WithDbAsync<T>(Func<SupplyGridDbContext, Task<T>> query)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<SupplyGridDbContext>());
    }
}

public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseEnvironment("Development");
        builder.UseSetting("Authentication:Mode", "Development");
        builder.UseSetting("Authentication:Development:SigningKey", TestTokens.SigningKey);
    }
}

// Every test class in this collection shares one SQL Server and runs one at a time, so a test
// can empty the tables without affecting another test.
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
