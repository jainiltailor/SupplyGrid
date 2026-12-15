using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SupplyGrid.Api.Health;

namespace SupplyGrid.Tests.Health;

public class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_returns_ok_when_the_database_is_available()
    {
        var client = CreateClient(HealthCheckResult.Healthy());

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.Equal(new HealthResponse("Healthy", HealthEndpoint.HealthyMessage), body);
    }

    [Fact]
    public async Task Health_returns_service_unavailable_when_the_database_is_down()
    {
        var client = CreateClient(HealthCheckResult.Unhealthy());

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.Equal(new HealthResponse("Unhealthy", HealthEndpoint.UnhealthyMessage), body);
    }

    // Replaces the real database check, so these tests run without SQL Server.
    private HttpClient CreateClient(HealthCheckResult databaseResult) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.Configure<HealthCheckServiceOptions>(options => options.Registrations.Clear());
            services.AddHealthChecks().AddCheck("database", () => databaseResult);
        })).CreateClient();
}
