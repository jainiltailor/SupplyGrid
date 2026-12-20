namespace SupplyGrid.Api.Inventory;

public enum ReservationStatus
{
    // The units are held for the customer.
    Active,

    // The units were given back and can be sold again.
    Released,

    // Nobody confirmed the reservation in time, so the units were given back automatically.
    Expired,

    // The reservation is part of an order. It no longer expires, and only the order can give the units back.
    Ordered,

    // The order was dispatched, so the units have left the warehouse. They are no longer on the shelf or reserved.
    Dispatched,
}

// Units of one product held in one warehouse for a customer, so nobody else can buy them.
public class Reservation
{
    // Used by Entity Framework when it reads a reservation from the database.
    private Reservation()
    {
    }

    public Reservation(Guid warehouseId, Guid productId, int quantity, DateTimeOffset createdAt, TimeSpan holdFor)
    {
        Id = Guid.CreateVersion7();
        WarehouseId = warehouseId;
        ProductId = productId;
        Quantity = quantity;
        Status = ReservationStatus.Active;
        CreatedAt = createdAt;
        ExpiresAt = createdAt + holdFor;
    }

    public Guid Id { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid ProductId { get; private set; }

    public int Quantity { get; private set; }

    public ReservationStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    // After this moment an active reservation is released automatically.
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ReleasedAt { get; private set; }
}
