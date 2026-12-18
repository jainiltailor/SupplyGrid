namespace SupplyGrid.Api.Inventory;

public record CreateReservationRequest(string? WarehouseCode, string? ProductCode, int? Quantity);

public record ReservationResponse(
    Guid Id,
    string WarehouseCode,
    string ProductCode,
    int Quantity,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ReleasedAt);
