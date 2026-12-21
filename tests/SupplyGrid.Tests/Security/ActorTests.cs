using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Tests.Security;

public class ActorTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private static ClaimsPrincipal User(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void A_person_is_recorded_with_id_and_name()
    {
        Assert.Equal(new Actor("id-1", "Sam Lee"), Actor.From(User(new Claim("oid", "id-1"), new Claim("sub", "other"), new Claim("name", " Sam Lee "))));
    }

    // Entra gives an application, such as the website, a token without a name.
    [Fact]
    public void An_application_without_a_name_is_recorded_by_its_id()
    {
        Assert.Equal(new Actor("app-1", "app-1"), Actor.From(User(new Claim("oid", "app-1"))));
    }

    [Fact]
    public void A_very_long_name_is_shortened()
    {
        Assert.Equal(Actor.MaxNameLength, Actor.From(User(new Claim("sub", "id-1"), new Claim("name", new string('n', 500)))).Name.Length);
    }

    // Otherwise the token could change stock without the audit log knowing who did it.
    [Fact]
    public async Task A_token_that_does_not_say_who_it_is_gets_401()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create([Roles.Manager], withUserId: false));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/warehouses")).StatusCode);
    }
}
