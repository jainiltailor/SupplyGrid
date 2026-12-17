using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Inventory;

public class StockRulesTests
{
    [Fact]
    public void A_valid_delivery_has_no_errors()
    {
        Assert.Empty(StockRules.ValidateReceipt(new ReceiveStockRequest("MUG-001", 25)));
    }

    [Theory]
    [InlineData(null, "Quantity is required.")]
    [InlineData(0, "Quantity must be at least 1.")]
    [InlineData(-3, "Quantity must be at least 1.")]
    [InlineData(100_001, "Quantity must be 100,000 or less in one delivery.")]
    public void An_invalid_quantity_is_rejected(int? quantity, string expected)
    {
        var errors = StockRules.ValidateReceipt(new ReceiveStockRequest("MUG-001", quantity));

        Assert.Equal([expected], errors["quantity"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_missing_product_code_is_rejected(string? productCode)
    {
        var errors = StockRules.ValidateReceipt(new ReceiveStockRequest(productCode, 5));

        Assert.Equal(["Product code is required."], errors["productCode"]);
    }

    [Fact]
    public void The_largest_allowed_delivery_is_accepted()
    {
        Assert.Empty(StockRules.ValidateReceipt(new ReceiveStockRequest("MUG-001", StockRules.MaxReceiveQuantity)));
    }

    [Fact]
    public void There_are_exactly_three_warehouses_with_unique_codes()
    {
        Assert.Equal(["MID", "NTH", "STH"], Warehouse.All.Select(w => w.Code).Order());
        Assert.Equal(3, Warehouse.All.Select(w => w.Id).Distinct().Count());
    }
}
