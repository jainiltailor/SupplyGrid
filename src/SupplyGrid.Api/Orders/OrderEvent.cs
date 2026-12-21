namespace SupplyGrid.Api.Orders;

public enum OrderEventType
{
    Placed,
    Confirmed,
    Dispatched,
    Cancelled,
}

// The outbox: something that happened to an order and still has to be handled in the background.
// It is saved in the same transaction as the order change, so either both are saved or neither is,
// and an event can never be lost between the database and the background worker.
public class OrderEvent
{
    // Used by Entity Framework when it reads an event from the database.
    private OrderEvent()
    {
    }

    public OrderEvent(Guid orderId, OrderEventType type, DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7();
        OrderId = orderId;
        Type = type;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    public OrderEventType Type { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    // How many times a worker has started handling this event.
    public int Attempts { get; private set; }

    // While set and in the future, one worker is handling the event and others leave it alone. If that
    // worker stops before finishing, the time passes and another worker takes the event over.
    public DateTimeOffset? LockedUntil { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public string? LastError { get; private set; }
}
