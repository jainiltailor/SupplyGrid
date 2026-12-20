using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Orders;

public class OrderRulesTests
{
    [Fact]
    public void A_valid_order_has_no_errors()
    {
        Assert.Empty(OrderRules.ValidatePlacement(new PlaceOrderRequest("WEB-10042", [Guid.CreateVersion7()])));
    }

    [Fact]
    public void An_order_with_nothing_filled_in_lists_both_problems()
    {
        var errors = OrderRules.ValidatePlacement(new PlaceOrderRequest(" ", null));

        Assert.Equal(["customerReference", "reservationIds"], errors.Keys.Order());
    }

    [Fact]
    public void A_customer_reference_longer_than_50_characters_is_rejected()
    {
        var errors = OrderRules.ValidatePlacement(new PlaceOrderRequest(new string('A', 51), [Guid.CreateVersion7()]));

        Assert.Equal(["Customer reference must be 50 characters or fewer."], errors["customerReference"]);
    }

    [Fact]
    public void More_than_20_reservations_are_rejected()
    {
        var ids = Enumerable.Range(0, 21).Select(_ => Guid.CreateVersion7()).ToList();

        var errors = OrderRules.ValidatePlacement(new PlaceOrderRequest("WEB-1", ids));

        Assert.Equal(["An order can hold 20 reservations or fewer."], errors["reservationIds"]);
    }

    [Fact]
    public void The_same_reservation_twice_is_rejected()
    {
        var id = Guid.CreateVersion7();

        var errors = OrderRules.ValidatePlacement(new PlaceOrderRequest("WEB-1", [id, id]));

        Assert.Equal(["Each reservation can appear only once."], errors["reservationIds"]);
    }
}

public class CancellationRuleTests
{
    [Theory]
    [InlineData(OrderStatus.Placed, true)]
    [InlineData(OrderStatus.Confirmed, true)]
    [InlineData(OrderStatus.Dispatched, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public void An_order_can_be_cancelled_until_it_is_dispatched(OrderStatus status, bool allowed)
    {
        Assert.Equal(allowed, OrderRules.CanBeCancelled(status));
    }
}
