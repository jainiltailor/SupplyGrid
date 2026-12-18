using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Inventory;

public class ReservationRulesTests
{
    [Fact]
    public void A_valid_reservation_has_no_errors()
    {
        Assert.Empty(ReservationRules.Validate(new CreateReservationRequest("NTH", "MUG-001", 2)));
    }

    [Fact]
    public void A_reservation_with_nothing_filled_in_lists_every_problem()
    {
        var errors = ReservationRules.Validate(new CreateReservationRequest(null, " ", null));

        Assert.Equal(["productCode", "quantity", "warehouseCode"], errors.Keys.Order());
    }

    [Theory]
    [InlineData(0, "Quantity must be at least 1.")]
    [InlineData(-1, "Quantity must be at least 1.")]
    [InlineData(1_001, "Quantity must be 1,000 or less in one reservation.")]
    public void An_invalid_quantity_is_rejected(int quantity, string expected)
    {
        var errors = ReservationRules.Validate(new CreateReservationRequest("NTH", "MUG-001", quantity));

        Assert.Equal([expected], errors["quantity"]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1_000)]
    public void The_smallest_and_largest_quantities_are_allowed(int quantity)
    {
        Assert.Empty(ReservationRules.Validate(new CreateReservationRequest("NTH", "MUG-001", quantity)));
    }
}
