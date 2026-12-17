using System.Globalization;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Api.Inventory;

public static class StockRules
{
    // One delivery is at most this many units. It catches typing mistakes such as an extra zero.
    public const int MaxReceiveQuantity = 100_000;

    public static Dictionary<string, string[]> ValidateReceipt(ReceiveStockRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (ProductRules.NormaliseCode(request.ProductCode).Length == 0)
        {
            errors["productCode"] = ["Product code is required."];
        }

        if (request.Quantity is not { } quantity)
        {
            errors["quantity"] = ["Quantity is required."];
        }
        else if (quantity <= 0)
        {
            errors["quantity"] = ["Quantity must be at least 1."];
        }
        else if (quantity > MaxReceiveQuantity)
        {
            errors["quantity"] = [$"Quantity must be {MaxReceiveQuantity.ToString("N0", CultureInfo.InvariantCulture)} or less in one delivery."];
        }

        return errors;
    }
}
