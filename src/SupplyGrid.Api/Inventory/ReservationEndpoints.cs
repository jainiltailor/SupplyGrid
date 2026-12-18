using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Database;

namespace SupplyGrid.Api.Inventory;

public static class ReservationEndpoints
{
    public static void MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        var reservations = app.MapGroup("/reservations").WithTags("Reservations");

        reservations.MapPost("/", CreateReservation)
            .WithSummary("Reserve stock for a customer")
            .WithDescription("Holds 1 to 1,000 units of a product in one warehouse, so nobody else can buy them, until expiresAt. Returns 400 for an invalid request, 404 for an unknown warehouse, or 409 if the warehouse does not have enough available.");
        reservations.MapGet("/{id:guid}", GetReservation)
            .WithSummary("Get one reservation")
            .WithDescription("Returns 404 if no reservation has this id.");
        reservations.MapPost("/{id:guid}/release", ReleaseReservation)
            .WithSummary("Release a reservation")
            .WithDescription("Gives the units back so they can be sold again. Releasing a reservation that is already released or expired changes nothing and returns it as it is.");
    }

    private static async Task<Results<Created<ReservationResponse>, ValidationProblem, ProblemHttpResult>> CreateReservation(
        CreateReservationRequest request,
        SupplyGridDbContext db,
        TimeProvider clock,
        IOptions<ReservationOptions> options,
        CancellationToken cancellationToken)
    {
        var errors = ReservationRules.Validate(request);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The reservation is not valid.");
        }

        var warehouseCode = ReservationRules.NormaliseWarehouseCode(request.WarehouseCode);
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Code == warehouseCode, cancellationToken);
        if (warehouse is null)
        {
            return TypedResults.Problem(
                title: "Warehouse not found.",
                detail: $"No warehouse has code {warehouseCode}. Use GET /warehouses to see the codes.",
                statusCode: StatusCodes.Status404NotFound);
        }

        var productCode = ProductRules.NormaliseCode(request.ProductCode);
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Code == productCode, cancellationToken);
        if (product is null)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["productCode"] = [$"No product has code {productCode}."] },
                title: "The reservation is not valid.");
        }

        var quantity = request.Quantity!.Value;

        // Holding the stock and recording the reservation happen together or not at all, so the
        // reserved count always equals the total of the active reservations.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (!await HoldStock(db, warehouse.Id, product.Id, quantity, cancellationToken))
        {
            var available = await AvailableStock(db, warehouse.Id, product.Id, cancellationToken);
            return TypedResults.Problem(
                title: "Not enough stock.",
                detail: $"{warehouse.Code} has {available} of {product.Code} available, so {quantity} cannot be reserved.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var reservation = new Reservation(warehouse.Id, product.Id, quantity, clock.GetUtcNow(), options.Value.HoldFor);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var response = ToResponse(reservation, warehouse.Code, product.Code);
        return TypedResults.Created($"/reservations/{reservation.Id}", response);
    }

    private static async Task<Results<Ok<ReservationResponse>, NotFound>> GetReservation(
        Guid id, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var response = await FindReservation(db, id, cancellationToken);
        return response is null ? TypedResults.NotFound() : TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<ReservationResponse>, NotFound>> ReleaseReservation(
        Guid id, SupplyGridDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (reservation is null)
        {
            return TypedResults.NotFound();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Only an active reservation can change to released, and SQL Server lets exactly one request
        // make that change. If two releases arrive at once, the second updates nothing, so the units
        // are given back once.
        var now = clock.GetUtcNow();
        var released = await db.Reservations
            .Where(r => r.Id == id && r.Status == ReservationStatus.Active)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, ReservationStatus.Released).SetProperty(r => r.ReleasedAt, now),
                cancellationToken);

        if (released == 1)
        {
            await db.StockLevels
                .Where(s => s.WarehouseId == reservation.WarehouseId && s.ProductId == reservation.ProductId)
                .ExecuteUpdateAsync(s => s.SetProperty(level => level.Reserved, level => level.Reserved - reservation.Quantity), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Ok((await FindReservation(db, id, cancellationToken))!);
    }

    // The "not enough stock" rule. Holds the units only if enough are available, and checks and
    // changes the count in one SQL statement:
    //
    //   UPDATE StockLevels SET Reserved = Reserved + n
    //   WHERE WarehouseId = @w AND ProductId = @p AND Quantity - Reserved >= n
    //
    // SQL Server locks the row while it runs, so two customers asking for the last unit at the same
    // moment cannot both pass the check: the second sees the first one's reservation and updates nothing.
    // Reading the available number first and updating afterwards would let both through.
    // Returns false when there is not enough, including when the warehouse has never stocked the product.
    private static async Task<bool> HoldStock(
        SupplyGridDbContext db, Guid warehouseId, Guid productId, int quantity, CancellationToken cancellationToken)
    {
        var updated = await db.StockLevels
            .Where(s => s.WarehouseId == warehouseId && s.ProductId == productId)
            .Where(s => s.Quantity - s.Reserved >= quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(level => level.Reserved, level => level.Reserved + quantity), cancellationToken);

        return updated == 1;
    }

    private static async Task<int> AvailableStock(
        SupplyGridDbContext db, Guid warehouseId, Guid productId, CancellationToken cancellationToken) =>
        await db.StockLevels
            .AsNoTracking()
            .Where(s => s.WarehouseId == warehouseId && s.ProductId == productId)
            .Select(s => s.Quantity - s.Reserved)
            .FirstOrDefaultAsync(cancellationToken);

    private static Task<ReservationResponse?> FindReservation(SupplyGridDbContext db, Guid id, CancellationToken cancellationToken) =>
        (from reservation in db.Reservations.AsNoTracking()
         join warehouse in db.Warehouses on reservation.WarehouseId equals warehouse.Id
         join product in db.Products on reservation.ProductId equals product.Id
         where reservation.Id == id
         select new ReservationResponse(
             reservation.Id,
             warehouse.Code,
             product.Code,
             reservation.Quantity,
             reservation.Status.ToString(),
             reservation.CreatedAt,
             reservation.ExpiresAt,
             reservation.ReleasedAt))
        .FirstOrDefaultAsync(cancellationToken);

    private static ReservationResponse ToResponse(Reservation reservation, string warehouseCode, string productCode) =>
        new(reservation.Id, warehouseCode, productCode, reservation.Quantity, reservation.Status.ToString(), reservation.CreatedAt, reservation.ExpiresAt, reservation.ReleasedAt);
}
