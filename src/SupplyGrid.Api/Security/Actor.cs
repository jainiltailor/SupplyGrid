using System.Security.Claims;

namespace SupplyGrid.Api.Security;

// Who is making a change: a person or application with a login token, or SupplyGrid itself.
public sealed record Actor(string Id, string Name)
{
    public const int MaxIdLength = 100;
    public const int MaxNameLength = 200;

    // Changes nobody asked for, such as a reservation running out of time.
    public static readonly Actor System = new("system", "SupplyGrid");

    // Every accepted token has a user id, because the login refuses one without it (see LoginSetup).
    public static Actor From(ClaimsPrincipal user)
    {
        var id = IdOf(user) ?? throw new InvalidOperationException("The login token has no user id.");

        // Names can change or be shared, and an application's token may have none. The id is what counts.
        var name = user.FindFirstValue("name");
        name = string.IsNullOrWhiteSpace(name) ? id : name.Trim();
        return new Actor(id, name.Length <= MaxNameLength ? name : name[..MaxNameLength]);
    }

    // Entra's object id, or the token's subject for development tokens.
    public static string? IdOf(ClaimsPrincipal user)
    {
        var id = user.FindFirstValue("oid") ?? user.FindFirstValue("sub");
        return id is { Length: > 0 and <= MaxIdLength } ? id : null;
    }
}
