using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Tests.Security;

// Who is turned away. The API checks the login before the endpoint runs, so these need no database.
public class AccessRulesTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private static readonly string AnyId = Guid.CreateVersion7().ToString();

    public static TheoryData<string, string> ProtectedEndpoints => new()
    {
        { "GET", "/audit" },
        { "GET", "/warehouses" },
        { "GET", "/warehouses/NTH/stock" },
        { "POST", "/warehouses/NTH/stock" },
        { "GET", $"/products/{AnyId}/stock" },
        { "POST", "/products" },
        { "POST", "/reservations" },
        { "POST", "/orders" },
        { "GET", $"/orders/{AnyId}" },
        { "GET", $"/orders/{AnyId}/notifications" },
        { "POST", $"/orders/{AnyId}/confirm" },
        { "POST", $"/orders/{AnyId}/cancel" },
        { "POST", $"/orders/{AnyId}/dispatch" },
        { "GET", $"/reservations/{AnyId}" },
        { "POST", $"/reservations/{AnyId}/release" },
    };

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task Every_protected_endpoint_needs_a_login(string method, string path)
    {
        var response = await factory.CreateClient().SendAsync(Request(method, path));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
    }

    // Seeing and receiving warehouse stock is for staff, not for the customer website.
    [Theory]
    [InlineData("GET", "/warehouses/NTH/stock")]
    [InlineData("POST", "/warehouses/NTH/stock")]
    [InlineData("POST", "/orders/01a29323-5de1-7cb6-8136-691c9a7ed09f/dispatch")]
    public async Task The_website_cannot_see_or_receive_warehouse_stock(string method, string path)
    {
        var response = await factory.CreateClientAs(Roles.Website).SendAsync(Request(method, path));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    // The audit log names the people behind each change.
    [Theory]
    [InlineData(Roles.Website)]
    [InlineData(Roles.Staff)]
    public async Task Only_managers_can_read_the_audit_log(string role)
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.CreateClientAs(role).GetAsync("/audit")).StatusCode);
    }

    [Fact]
    public async Task A_login_with_no_role_can_use_nothing_protected()
    {
        var client = factory.CreateClientAs();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/warehouses")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/reservations", new { })).StatusCode);
    }

    [Fact]
    public async Task A_role_the_api_does_not_know_is_refused()
    {
        var response = await factory.CreateClientAs("Administrator").GetAsync("/warehouses");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    public static TheoryData<string, string> BadTokens => new()
    {
        { "expired an hour ago", TestTokens.Create([Roles.Manager], validFor: TimeSpan.FromHours(-1)) },
        { "signed with another key", TestTokens.Create([Roles.Manager], signingKey: Convert.ToBase64String(new byte[32])) },
        { "from another issuer", TestTokens.Create([Roles.Manager], issuer: "someone-else") },
        { "for another API", TestTokens.Create([Roles.Manager], audience: "another-api") },
        { "with its signature removed", Unsigned(TestTokens.Create([Roles.Manager])) },
        { "not a token at all", "not-a-token" },
    };

    [Theory]
    [MemberData(nameof(BadTokens))]
    public async Task A_bad_token_is_refused(string why, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/warehouses");

        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"A token {why} got {(int)response.StatusCode}.");
    }

    [Fact]
    public void Development_tokens_are_refused_outside_development()
    {
        using var production = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var exception = Assert.Throws<InvalidOperationException>(() => production.CreateClient());

        Assert.Contains("Development tokens are only allowed in the Development environment, not Production", exception.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("dG9vLXNob3J0")]
    [InlineData("not base64!")]
    public void A_missing_or_weak_signing_key_stops_the_api_starting(string key)
    {
        using var weak = factory.WithWebHostBuilder(builder => builder.UseSetting("Authentication:Development:SigningKey", key));

        var exception = Assert.Throws<InvalidOperationException>(() => weak.CreateClient());

        Assert.Contains("SigningKey must be at least 32 random bytes", exception.Message);
    }

    [Fact]
    public void Entra_mode_checks_tokens_against_the_tenant_and_the_api()
    {
        using var entra = factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("Authentication:Mode", "Entra")
            .UseSetting("Authentication:Entra:TenantId", "11111111-2222-3333-4444-555555555555")
            .UseSetting("Authentication:Entra:Audience", "api://supplygrid"));

        var jwt = entra.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

        Assert.Equal("https://login.microsoftonline.com/11111111-2222-3333-4444-555555555555/v2.0", jwt.Authority);
        Assert.Equal("api://supplygrid", jwt.Audience);
        Assert.Equal("roles", jwt.TokenValidationParameters.RoleClaimType);
    }

    [Fact]
    public void Entra_mode_without_a_tenant_stops_the_api_starting()
    {
        using var entra = factory.WithWebHostBuilder(builder => builder.UseSetting("Authentication:Mode", "Entra"));

        var exception = Assert.Throws<InvalidOperationException>(() => entra.CreateClient());

        Assert.Contains("TenantId and Authentication:Entra:Audience must both be set", exception.Message);
    }

    private static HttpRequestMessage Request(string method, string path) =>
        new(new HttpMethod(method), path) { Content = method == "POST" ? JsonContent.Create(new { }) : null };

    // Keeps the header and claims but drops the signature, the classic way to forge a token.
    private static string Unsigned(string token) => string.Join('.', token.Split('.').Take(2)) + ".";
}
