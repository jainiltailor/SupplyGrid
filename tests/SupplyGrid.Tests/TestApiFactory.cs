using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests;

// The API for tests that do not need a database. It accepts development tokens signed with the
// test run's random key.
public class TestApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Authentication:Mode", "Development");
        builder.UseSetting("Authentication:Development:SigningKey", TestTokens.SigningKey);
    }

    public HttpClient CreateClientAs(params string[] roles) => CreateClient().LogInAs(roles);
}
