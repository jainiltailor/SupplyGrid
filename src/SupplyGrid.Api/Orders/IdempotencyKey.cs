namespace SupplyGrid.Api.Orders;

// Remembers an Idempotency-Key a caller sent with an order, so the same request sent again returns the
// same order instead of creating a second one.
public class IdempotencyKey
{
    // Used by Entity Framework when it reads a key from the database.
    private IdempotencyKey()
    {
    }

    public IdempotencyKey(string owner, string key, string requestFingerprint, DateTimeOffset createdAt)
    {
        Id = Guid.CreateVersion7();
        Owner = owner;
        Key = key;
        RequestFingerprint = requestFingerprint;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    // Who sent the key. Two callers can choose the same key without seeing each other's orders.
    public string Owner { get; private set; } = string.Empty;

    public string Key { get; private set; } = string.Empty;

    // A fingerprint of the request body, so the same key sent with a different order is refused.
    public string RequestFingerprint { get; private set; } = string.Empty;

    public Guid? OrderId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public void Complete(Guid orderId) => OrderId = orderId;
}
