using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace SupplyGrid.Api.Orders;

public static class IdempotencyRules
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeaderName = "Idempotency-Replayed";
    public const int MaxKeyLength = 100;
    public const int MaxOwnerLength = 100;

    // Returns an error message, or null if the key is fine. A missing key is allowed: the order is then
    // placed normally, without protection against being sent twice.
    public static string? Validate(string? key)
    {
        if (key is null)
        {
            return null;
        }

        if (key.Length == 0 || key.Length > MaxKeyLength)
        {
            return $"{HeaderName} must be 1 to {MaxKeyLength} characters.";
        }

        // Visible ASCII only, such as a GUID, so keys compare the same everywhere.
        return key.All(c => c is >= '!' and <= '~') ? null : $"{HeaderName} can only contain visible ASCII characters, with no spaces.";
    }

    // Who the caller is: Entra's object id, or the token's subject for development tokens.
    public static string? OwnerOf(ClaimsPrincipal user)
    {
        var owner = user.FindFirstValue("oid") ?? user.FindFirstValue("sub");
        return owner is { Length: > 0 and <= MaxOwnerLength } ? owner : null;
    }

    // The same order request always gives the same fingerprint; any change to it gives a different one.
    public static string Fingerprint(PlaceOrderRequest request)
    {
        var text = string.Join('\n', [request.CustomerReference?.Trim() ?? string.Empty, .. (request.ReservationIds ?? []).Select(id => id.ToString())]);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
