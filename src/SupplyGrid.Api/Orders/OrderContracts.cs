namespace SupplyGrid.Api.Orders;

public record PlaceOrderRequest(string? CustomerReference, IReadOnlyList<Guid>? ReservationIds);

public record OrderLineResponse(Guid ReservationId, string WarehouseCode, string ProductCode, int Quantity);

public record OrderNotificationResponse(string Type, string Message, DateTimeOffset OccurredAt, DateTimeOffset CreatedAt);

public record OrderResponse(
    Guid Id,
    string CustomerReference,
    string Status,
    DateTimeOffset PlacedAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? DispatchedAt,
    DateTimeOffset? CancelledAt,
    IReadOnlyList<OrderLineResponse> Lines);
