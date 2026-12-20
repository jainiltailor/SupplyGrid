namespace SupplyGrid.Api.Orders;

// An order moves forward only: Placed, then Confirmed, then Dispatched. It can be Cancelled until it is dispatched.
public enum OrderStatus
{
    // The customer has ordered the reserved items, but payment is not confirmed yet.
    Placed,

    // Payment is confirmed, so the warehouse can pack and send it.
    Confirmed,

    // The items have left the warehouse.
    Dispatched,

    // The order was cancelled and its stock given back.
    Cancelled,
}

public class Order
{
    private readonly List<OrderLine> lines = [];

    // Used by Entity Framework when it reads an order from the database.
    private Order()
    {
    }

    public Order(string customerReference, DateTimeOffset placedAt, IEnumerable<OrderLine> lines)
    {
        Id = Guid.CreateVersion7();
        CustomerReference = customerReference;
        Status = OrderStatus.Placed;
        PlacedAt = placedAt;
        this.lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    // The website's own reference for the order, such as WEB-10042, so both systems can find it.
    public string CustomerReference { get; private set; } = string.Empty;

    public OrderStatus Status { get; private set; }

    public DateTimeOffset PlacedAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public DateTimeOffset? DispatchedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public IReadOnlyList<OrderLine> Lines => lines;
}

// One reserved item in an order. Each reservation can belong to only one order.
public class OrderLine
{
    // Used by Entity Framework when it reads an order line from the database.
    private OrderLine()
    {
    }

    public OrderLine(int lineNumber, Guid reservationId, Guid warehouseId, Guid productId, int quantity)
    {
        Id = Guid.CreateVersion7();
        LineNumber = lineNumber;
        ReservationId = reservationId;
        WarehouseId = warehouseId;
        ProductId = productId;
        Quantity = quantity;
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    // 1, 2, 3... in the order the customer listed the reservations, so the order always reads the same way.
    public int LineNumber { get; private set; }

    public Guid ReservationId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid ProductId { get; private set; }

    public int Quantity { get; private set; }
}
