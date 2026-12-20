using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Orders;

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/orders").WithTags("Orders");

        orders.MapPost("/", PlaceOrder)
            .RequireAuthorization(Policies.CanReserve)
            .WithSummary("Place an order")
            .WithDescription("Turns 1 to 20 active reservations into an order. The reservations stop expiring. Returns 400 for an invalid request, or 409 if a reservation has been released, has expired or is already in an order. Roles: Website, Staff or Manager.");
        orders.MapGet("/{id:guid}", GetOrder)
            .RequireAuthorization(Policies.CanReserve)
            .WithSummary("Get one order")
            .WithDescription("Returns 404 if no order has this id. Roles: Website, Staff or Manager.");
    }

    private static async Task<Results<Created<OrderResponse>, ValidationProblem, ProblemHttpResult>> PlaceOrder(
        PlaceOrderRequest request, SupplyGridDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var errors = OrderRules.ValidatePlacement(request);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The order is not valid.");
        }

        var ids = request.ReservationIds!;
        var found = await db.Reservations.AsNoTracking().Where(r => ids.Contains(r.Id)).Select(r => r.Id).ToListAsync(cancellationToken);
        var unknown = ids.Except(found).ToList();
        if (unknown.Count > 0)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["reservationIds"] = unknown.Select(id => $"No reservation has id {id}.").ToArray() },
                title: "The order is not valid.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Each reservation changes from Active to Ordered in one SQL statement, so it can only be taken once:
        // by this order, by another order, by the customer releasing it, or by expiry, whichever is first.
        var notActive = new List<Guid>();
        foreach (var id in ids)
        {
            var taken = await db.Reservations
                .Where(r => r.Id == id && r.Status == ReservationStatus.Active)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReservationStatus.Ordered), cancellationToken);
            if (taken == 0)
            {
                notActive.Add(id);
            }
        }

        if (notActive.Count > 0)
        {
            // Nothing is changed: every reservation taken above goes back to Active.
            await transaction.RollbackAsync(cancellationToken);
            return TypedResults.Problem(
                title: "A reservation cannot be ordered.",
                detail: $"These reservations have been released, have expired or are already in an order: {string.Join(", ", notActive)}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var reservations = await db.Reservations.AsNoTracking().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
        var lines = ids.Select(id => reservations.Single(r => r.Id == id))
            .Select((r, index) => new OrderLine(index + 1, r.Id, r.WarehouseId, r.ProductId, r.Quantity));
        var order = new Order(request.CustomerReference!.Trim(), clock.GetUtcNow(), lines);

        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Created($"/orders/{order.Id}", (await FindOrder(db, order.Id, cancellationToken))!);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetOrder(
        Guid id, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var order = await FindOrder(db, id, cancellationToken);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(order);
    }

    internal static async Task<OrderResponse?> FindOrder(SupplyGridDbContext db, Guid id, CancellationToken cancellationToken)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var warehouses = await db.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Code, cancellationToken);
        var productIds = order.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Code, cancellationToken);

        return new OrderResponse(
            order.Id,
            order.CustomerReference,
            order.Status.ToString(),
            order.PlacedAt,
            order.ConfirmedAt,
            order.DispatchedAt,
            order.CancelledAt,
            order.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new OrderLineResponse(l.ReservationId, warehouses[l.WarehouseId], products[l.ProductId], l.Quantity))
                .ToList());
    }
}
