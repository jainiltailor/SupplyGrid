namespace SupplyGrid.Api.Orders;

public static class OrderRules
{
    public const int MaxCustomerReferenceLength = 50;

    // An order holds at most this many reservations, which is far more than one basket needs.
    public const int MaxReservationsPerOrder = 20;

    public static Dictionary<string, string[]> ValidatePlacement(PlaceOrderRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        var reference = request.CustomerReference?.Trim() ?? string.Empty;
        if (reference.Length == 0)
        {
            errors["customerReference"] = ["Customer reference is required."];
        }
        else if (reference.Length > MaxCustomerReferenceLength)
        {
            errors["customerReference"] = [$"Customer reference must be {MaxCustomerReferenceLength} characters or fewer."];
        }

        var ids = request.ReservationIds ?? [];
        if (ids.Count == 0)
        {
            errors["reservationIds"] = ["At least one reservation is required."];
        }
        else if (ids.Count > MaxReservationsPerOrder)
        {
            errors["reservationIds"] = [$"An order can hold {MaxReservationsPerOrder} reservations or fewer."];
        }
        else if (ids.Distinct().Count() != ids.Count)
        {
            errors["reservationIds"] = ["Each reservation can appear only once."];
        }

        return errors;
    }
}
