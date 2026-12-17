namespace SupplyGrid.Api.Inventory;

// How many units of one product one warehouse holds. There is at most one row per warehouse and product.
public class StockLevel
{
    // Used by Entity Framework when it reads a stock level from the database.
    private StockLevel()
    {
    }

    public StockLevel(Guid warehouseId, Guid productId, int quantity)
    {
        WarehouseId = warehouseId;
        ProductId = productId;
        Quantity = quantity;
    }

    public Guid WarehouseId { get; private set; }

    public Guid ProductId { get; private set; }

    public int Quantity { get; private set; }
}
