using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Audit;

// The actions that are recorded: everything that changes the catalogue, the stock or an order.
//
// Not recorded, on purpose:
// - Reading something, because it changes nothing and would bury the changes in noise.
// - Requests that were refused or repeated, because nothing changed.
// - Customer notifications, because they follow from an order change that is already recorded.
public enum AuditAction
{
    ProductCreated,
    StockReceived,
    StockReserved,
    ReservationReleased,
    ReservationExpired,
    OrderPlaced,
    OrderConfirmed,
    OrderDispatched,
    OrderCancelled,
}

// One change: who made it, when, and what it was. Entries are only ever added. A database trigger
// refuses to change or delete them.
public class AuditEntry
{
    public const int MaxDetailsLength = 1000;

    // Used by Entity Framework when it reads an entry from the database.
    private AuditEntry()
    {
    }

    public AuditEntry(AuditAction action, Actor actor, DateTimeOffset occurredAt, string details)
    {
        Action = action;
        ActorId = actor.Id;
        ActorName = actor.Name;
        OccurredAt = occurredAt;
        Details = details.Length <= MaxDetailsLength ? details : details[..MaxDetailsLength];
    }

    // Numbered by the database, so entries can be read newest first and page by page.
    public long Id { get; private set; }

    public AuditAction Action { get; private set; }

    public string ActorId { get; private set; } = string.Empty;

    // The name as it was at the time, so the entry still makes sense if the person's name changes.
    public string ActorName { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    // What changed, in words, such as "5 x MUG-001 into NTH".
    public string Details { get; private set; } = string.Empty;

    // What the change was about, used to find entries. Order entries are found by product through the order's lines.
    public Guid? ProductId { get; init; }

    public Guid? ReservationId { get; init; }

    public Guid? OrderId { get; init; }
}
