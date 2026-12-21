using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Audit;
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
            .WithDescription("Turns 1 to 20 active reservations into an order. The reservations stop expiring. Send an Idempotency-Key header, such as a new GUID, to make retries safe: the same key with the same request returns the first order again, with Idempotency-Replayed: true, instead of creating a second one. The same key with a different request returns 422. Returns 400 for an invalid request, or 409 if a reservation has been released, has expired or is already in an order. Roles: Website, Staff or Manager.");
        orders.MapGet("/{id:guid}", GetOrder)
            .RequireAuthorization(Policies.CanReserve)
            .WithSummary("Get one order")
            .WithDescription("Returns 404 if no order has this id. Roles: Website, Staff or Manager.");
        orders.MapGet("/{id:guid}/notifications", GetNotifications)
            .RequireAuthorization(Policies.CanReserve)
            .WithSummary("See the messages a customer received about an order")
            .WithDescription("Oldest first. The background worker writes them, so a new message can take a few seconds to appear. Returns 404 if no order has this id. Roles: Website, Staff or Manager.");
        orders.MapPost("/{id:guid}/confirm", ConfirmOrder)
            .RequireAuthorization(Policies.CanReserve)
            .WithSummary("Confirm an order once it is paid for")
            .WithDescription("Moves a placed order to Confirmed. Confirming it again changes nothing. Returns 409 if the order is dispatched or cancelled, or 404 if no order has this id. Roles: Website, Staff or Manager.");
        orders.MapPost("/{id:guid}/dispatch", DispatchOrder)
            .RequireAuthorization(Policies.CanManageStock)
            .WithSummary("Dispatch a confirmed order")
            .WithDescription("Moves a confirmed order to Dispatched and takes its items off the shelf. Dispatching it again changes nothing. Returns 409 if the order is not confirmed yet or is cancelled, or 404 if no order has this id. Roles: Staff or Manager.");
        orders.MapPost("/{id:guid}/cancel", CancelOrder)
            .RequireAuthorization(Policies.CanReserve)
            .WithSummary("Cancel an order")
            .WithDescription("Cancels a placed or confirmed order and gives its stock back. Cancelling it again changes nothing. Returns 409 if the order is already dispatched, or 404 if no order has this id. Roles: Website, Staff or Manager.");
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound, ProblemHttpResult>> CancelOrder(
        Guid id, ClaimsPrincipal user, SupplyGridDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Checked and changed in one statement, so a cancel and a dispatch at the same moment cannot both win.
        var moved = await db.Orders
            .Where(o => o.Id == id && OrderRules.CanBeCancelledFrom.Contains(o.Status))
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Cancelled)
                .SetProperty(o => o.CancelledAt, now), cancellationToken);

        if (moved == 1)
        {
            // The items never left the shelf, so only the reserved count goes down and they are available again.
            var lines = await db.Orders.AsNoTracking().Where(o => o.Id == id).SelectMany(o => o.Lines).ToListAsync(cancellationToken);
            foreach (var line in lines)
            {
                await db.StockLevels
                    .Where(s => s.WarehouseId == line.WarehouseId && s.ProductId == line.ProductId)
                    .ExecuteUpdateAsync(s => s.SetProperty(level => level.Reserved, level => level.Reserved - line.Quantity), cancellationToken);
            }

            var reservationIds = lines.Select(l => l.ReservationId).ToList();
            await db.Reservations
                .Where(r => reservationIds.Contains(r.Id) && r.Status == ReservationStatus.Ordered)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, ReservationStatus.Released)
                    .SetProperty(r => r.ReleasedAt, now), cancellationToken);
            await RecordAsync(db, id, OrderEventType.Cancelled, AuditAction.OrderCancelled, Actor.From(user), now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await StepResult(db, id, moved, OrderStatus.Cancelled, "cancelled", cancellationToken);
    }

    // An order only moves forward. Each step changes the status in one SQL statement that also checks the
    // status it starts from, so two requests at the same moment cannot both make the same step.
    private static async Task<Results<Ok<OrderResponse>, NotFound, ProblemHttpResult>> ConfirmOrder(
        Guid id, ClaimsPrincipal user, SupplyGridDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var moved = await db.Orders
            .Where(o => o.Id == id && o.Status == OrderStatus.Placed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Confirmed)
                .SetProperty(o => o.ConfirmedAt, now), cancellationToken);

        if (moved == 1)
        {
            await RecordAsync(db, id, OrderEventType.Confirmed, AuditAction.OrderConfirmed, Actor.From(user), now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await StepResult(db, id, moved, OrderStatus.Confirmed, "confirmed", cancellationToken);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound, ProblemHttpResult>> DispatchOrder(
        Guid id, ClaimsPrincipal user, SupplyGridDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var moved = await db.Orders
            .Where(o => o.Id == id && o.Status == OrderStatus.Confirmed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OrderStatus.Dispatched)
                .SetProperty(o => o.DispatchedAt, now), cancellationToken);

        if (moved == 1)
        {
            // The items leave the shelf: they stop counting as stock and as reserved, in the same transaction.
            var lines = await db.Orders.AsNoTracking().Where(o => o.Id == id).SelectMany(o => o.Lines).ToListAsync(cancellationToken);
            foreach (var line in lines)
            {
                await db.StockLevels
                    .Where(s => s.WarehouseId == line.WarehouseId && s.ProductId == line.ProductId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(level => level.Quantity, level => level.Quantity - line.Quantity)
                        .SetProperty(level => level.Reserved, level => level.Reserved - line.Quantity), cancellationToken);
            }

            var reservationIds = lines.Select(l => l.ReservationId).ToList();
            await db.Reservations
                .Where(r => reservationIds.Contains(r.Id) && r.Status == ReservationStatus.Ordered)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReservationStatus.Dispatched), cancellationToken);
            await RecordAsync(db, id, OrderEventType.Dispatched, AuditAction.OrderDispatched, Actor.From(user), now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await StepResult(db, id, moved, OrderStatus.Dispatched, "dispatched", cancellationToken);
    }

    // Saves the event for the worker and the audit entry in the caller's transaction, so they are saved
    // only if the order change is. A step that changes nothing, such as a retry, records nothing.
    private static async Task RecordAsync(
        SupplyGridDbContext db,
        Guid orderId,
        OrderEventType type,
        AuditAction action,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var order = (await FindOrder(db, orderId, cancellationToken))!;
        var lines = string.Join(", ", order.Lines.Select(l => $"{l.Quantity} x {l.ProductCode} from {l.WarehouseCode}"));

        db.OrderEvents.Add(new OrderEvent(orderId, type, now));
        db.AuditEntries.Add(new AuditEntry(action, actor, now, $"{order.CustomerReference}: {lines}") { OrderId = orderId });
        await db.SaveChangesAsync(cancellationToken);
    }

    // After a step: 200 if the order is now in the wanted status (also when a retry finds it already there),
    // 404 if there is no such order, or 409 explaining why the step is not possible.
    private static async Task<Results<Ok<OrderResponse>, NotFound, ProblemHttpResult>> StepResult(
        SupplyGridDbContext db, Guid id, int moved, OrderStatus wanted, string verb, CancellationToken cancellationToken)
    {
        var order = await FindOrder(db, id, cancellationToken);
        if (order is null)
        {
            return TypedResults.NotFound();
        }

        if (moved == 1 || order.Status == wanted.ToString())
        {
            return TypedResults.Ok(order);
        }

        return TypedResults.Problem(
            title: $"The order cannot be {verb}.",
            detail: $"The order is {order.Status}, so it cannot be {verb}.",
            statusCode: StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Created<OrderResponse>, ValidationProblem, ProblemHttpResult>> PlaceOrder(
        PlaceOrderRequest request,
        [FromHeader(Name = IdempotencyRules.HeaderName)] string? idempotencyKey,
        ClaimsPrincipal user,
        HttpContext context,
        SupplyGridDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        // ASP.NET Core reads an empty header as no header. An empty key is a mistake on the caller's side, and
        // treating it as no key would leave the caller unprotected without telling them, so it is refused.
        if (idempotencyKey is null && context.Request.Headers.ContainsKey(IdempotencyRules.HeaderName))
        {
            idempotencyKey = string.Empty;
        }

        var errors = OrderRules.ValidatePlacement(request);
        if (IdempotencyRules.Validate(idempotencyKey) is { } keyError)
        {
            errors[IdempotencyRules.HeaderName] = [keyError];
        }

        var owner = IdempotencyRules.OwnerOf(user);
        if (idempotencyKey is not null && owner is null)
        {
            errors[IdempotencyRules.HeaderName] = ["Your login token has no user id, so an Idempotency-Key cannot be used."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The order is not valid.");
        }

        var fingerprint = IdempotencyRules.Fingerprint(request);
        if (idempotencyKey is not null && await FindKey(db, owner!, idempotencyKey, cancellationToken) is { } earlier)
        {
            return await Replay(db, context, earlier, fingerprint, cancellationToken);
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

        // The key is claimed first, inside the transaction. A copy of this request arriving at the same moment
        // waits here until this one finishes. If this one succeeds, the copy is refused as a duplicate and
        // replays this order. If this one fails, the claim is rolled back and the copy is handled normally.
        IdempotencyKey? claim = null;
        if (idempotencyKey is not null)
        {
            claim = new IdempotencyKey(owner!, idempotencyKey, fingerprint, clock.GetUtcNow());
            db.IdempotencyKeys.Add(claim);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                var winner = await FindKey(db, owner!, idempotencyKey, cancellationToken);
                return await Replay(db, context, winner!, fingerprint, cancellationToken);
            }
        }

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
            // Nothing is changed: every reservation taken above goes back to Active, and the key is freed.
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
        claim?.Complete(order.Id);
        await db.SaveChangesAsync(cancellationToken);
        await RecordAsync(db, order.Id, OrderEventType.Placed, AuditAction.OrderPlaced, Actor.From(user), order.PlacedAt, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Created($"/orders/{order.Id}", (await FindOrder(db, order.Id, cancellationToken))!);
    }

    private static Task<IdempotencyKey?> FindKey(SupplyGridDbContext db, string owner, string key, CancellationToken cancellationToken) =>
        db.IdempotencyKeys.AsNoTracking().FirstOrDefaultAsync(k => k.Owner == owner && k.Key == key, cancellationToken);

    // A repeated request gets the first response again: the same order, 201 and its location, marked as a replay.
    private static async Task<Results<Created<OrderResponse>, ValidationProblem, ProblemHttpResult>> Replay(
        SupplyGridDbContext db, HttpContext context, IdempotencyKey earlier, string fingerprint, CancellationToken cancellationToken)
    {
        if (earlier.RequestFingerprint != fingerprint)
        {
            return TypedResults.Problem(
                title: "This Idempotency-Key was used for a different order.",
                detail: "Send a new Idempotency-Key for a new order. Reuse a key only to retry exactly the same request.",
                statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        context.Response.Headers[IdempotencyRules.ReplayedHeaderName] = "true";
        var order = await FindOrder(db, earlier.OrderId!.Value, cancellationToken);
        return TypedResults.Created($"/orders/{order!.Id}", order);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetOrder(
        Guid id, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var order = await FindOrder(db, id, cancellationToken);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(order);
    }

    private static async Task<Results<Ok<List<OrderNotificationResponse>>, NotFound>> GetNotifications(
        Guid id, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Orders.AnyAsync(o => o.Id == id, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var notifications = await db.OrderNotifications.AsNoTracking()
            .Where(n => n.OrderId == id)
            .OrderBy(n => n.OccurredAt)
            .Select(n => new OrderNotificationResponse(n.Type.ToString(), n.Message, n.OccurredAt, n.CreatedAt))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(notifications);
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
