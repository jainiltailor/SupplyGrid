using System.Globalization;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Api.Inventory;

public static class ReservationRules
{
    // One reservation is at most this many units, which is far more than one customer order needs.
    public const int MaxReserveQuantity = 1_000;

    public static string NormaliseWarehouseCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    public static Dictionary<string, string[]> Validate(CreateReservationRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (NormaliseWarehouseCode(request.WarehouseCode).Length == 0)
        {
            errors["warehouseCode"] = ["Warehouse code is required."];
        }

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
        else if (quantity > MaxReserveQuantity)
        {
            errors["quantity"] = [$"Quantity must be {MaxReserveQuantity.ToString("N0", CultureInfo.InvariantCulture)} or less in one reservation."];
        }

        return errors;
    }
}
