namespace SupplyGrid.Api.Inventory;

public record WarehouseResponse(Guid Id, string Code, string Name);

public record ReceiveStockRequest(string? ProductCode, int? Quantity);

public record StockLineResponse(string ProductCode, string ProductName, int Quantity);

public record WarehouseStockResponse(string WarehouseCode, string WarehouseName, IReadOnlyList<StockLineResponse> Lines);

public record ProductStockLineResponse(string WarehouseCode, string WarehouseName, int Quantity);

public record ProductStockResponse(string ProductCode, int TotalQuantity, IReadOnlyList<ProductStockLineResponse> Warehouses);

public record ReceiveStockResponse(string WarehouseCode, string ProductCode, int Received, int Quantity);
