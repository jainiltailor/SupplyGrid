using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Tests.Security;

// Makes development login tokens for tests. The signing key is new and random on every test run,
// so no key is stored in the repository.
public static class TestTokens
{
    public static readonly string SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static string Create(
        IEnumerable<string> roles,
        string name = "Test user",
        TimeSpan? validFor = null,
        string? signingKey = null,
        string issuer = LoginOptions.DevelopmentIssuer,
        string audience = LoginOptions.DevelopmentAudience,
        bool withUserId = true)
    {
        var now = DateTime.UtcNow;
        var expires = now + (validFor ?? TimeSpan.FromHours(1));
        var claims = new List<Claim> { new("name", name) };
        if (withUserId)
        {
            claims.Add(new Claim("sub", Guid.NewGuid().ToString()));
        }

        claims.AddRange(roles.Select(role => new Claim("roles", role)));

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = issuer,
            Audience = audience,
            NotBefore = expires < now ? expires.AddMinutes(-5) : now,
            IssuedAt = expires < now ? expires.AddMinutes(-5) : now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Convert.FromBase64String(signingKey ?? SigningKey)), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static HttpClient LogInAsPerson(this HttpClient client, string name, string role)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Create([role], name));
        return client;
    }

    public static HttpClient LogInAs(this HttpClient client, params string[] roles)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Create(roles));
        return client;
    }
}
