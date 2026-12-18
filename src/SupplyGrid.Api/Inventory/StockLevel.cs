namespace SupplyGrid.Api.Inventory;

// How many units of one product one warehouse holds, and how many of those are promised to customers.
// There is at most one row per warehouse and product.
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

    // Units physically in the warehouse.
    public int Quantity { get; private set; }

    // Units held for customers by active reservations. They are still on the shelf, but cannot be sold again.
    // Available to sell is Quantity - Reserved.
    public int Reserved { get; private set; }
}
