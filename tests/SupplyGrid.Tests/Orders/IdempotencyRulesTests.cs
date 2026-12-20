using System.Security.Claims;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Orders;

public class IdempotencyRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("order-WEB-10042-attempt")]
    public void Missing_or_well_formed_keys_are_accepted(string? key)
    {
        Assert.Null(IdempotencyRules.Validate(key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("caf\u00e9")]
    public void Empty_or_unusual_keys_are_refused(string key)
    {
        Assert.NotNull(IdempotencyRules.Validate(key));
    }

    [Fact]
    public void A_key_longer_than_100_characters_is_refused()
    {
        Assert.Null(IdempotencyRules.Validate(new string('k', 100)));
        Assert.NotNull(IdempotencyRules.Validate(new string('k', 101)));
    }

    [Fact]
    public void The_same_request_always_has_the_same_fingerprint()
    {
        var ids = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };

        Assert.Equal(
            IdempotencyRules.Fingerprint(new PlaceOrderRequest("WEB-1", ids)),
            IdempotencyRules.Fingerprint(new PlaceOrderRequest(" WEB-1 ", [.. ids])));
    }

    [Fact]
    public void Any_change_to_the_request_changes_the_fingerprint()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var original = IdempotencyRules.Fingerprint(new PlaceOrderRequest("WEB-1", [first, second]));

        Assert.NotEqual(original, IdempotencyRules.Fingerprint(new PlaceOrderRequest("WEB-2", [first, second])));
        Assert.NotEqual(original, IdempotencyRules.Fingerprint(new PlaceOrderRequest("WEB-1", [second, first])));
        Assert.NotEqual(original, IdempotencyRules.Fingerprint(new PlaceOrderRequest("WEB-1", [first])));
    }

    [Fact]
    public void The_owner_is_the_entra_object_id_or_the_token_subject()
    {
        static ClaimsPrincipal User(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

        Assert.Equal("entra-oid", IdempotencyRules.OwnerOf(User(new Claim("oid", "entra-oid"), new Claim("sub", "subject"))));
        Assert.Equal("subject", IdempotencyRules.OwnerOf(User(new Claim("sub", "subject"))));
        Assert.Null(IdempotencyRules.OwnerOf(User(new Claim("name", "No id"))));
    }
}
