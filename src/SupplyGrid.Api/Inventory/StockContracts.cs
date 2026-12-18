namespace SupplyGrid.Api.Inventory;

public record WarehouseResponse(Guid Id, string Code, string Name);

public record ReceiveStockRequest(string? ProductCode, int? Quantity);

// Quantity is on the shelf, Reserved is promised to customers, and Available is what can still be sold.
public record StockLineResponse(string ProductCode, string ProductName, int Quantity, int Reserved, int Available);

public record WarehouseStockResponse(string WarehouseCode, string WarehouseName, IReadOnlyList<StockLineResponse> Lines);

public record ProductStockLineResponse(string WarehouseCode, string WarehouseName, int Quantity, int Reserved, int Available);

public record ProductStockResponse(
    string ProductCode, int TotalQuantity, int TotalReserved, int TotalAvailable, IReadOnlyList<ProductStockLineResponse> Warehouses);

public record ReceiveStockResponse(string WarehouseCode, string ProductCode, int Received, int Quantity);
