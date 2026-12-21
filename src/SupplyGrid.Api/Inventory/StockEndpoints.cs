using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Audit;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Inventory;

public static class StockEndpoints
{
    public static void MapStockEndpoints(this IEndpointRouteBuilder app)
    {
        var warehouses = app.MapGroup("/warehouses").WithTags("Warehouses and stock");
        warehouses.MapGet("/", ListWarehouses)
            .WithSummary("List the warehouses")
            .WithDescription("The three warehouses: NTH (North), MID (Midlands) and STH (South). Roles: Website, Staff or Manager.")
            .RequireAuthorization(Policies.CanReserve);
        warehouses.MapGet("/{warehouseCode}/stock", GetWarehouseStock)
            .WithSummary("See the stock in one warehouse")
            .WithDescription("Lists every product the warehouse holds, sorted by product code, with the quantity on the shelf, how much is reserved and how much is available. Returns 404 for an unknown warehouse code. Roles: Staff or Manager.")
            .RequireAuthorization(Policies.CanManageStock);
        warehouses.MapPost("/{warehouseCode}/stock", ReceiveStock)
            .WithSummary("Receive a delivery into a warehouse")
            .WithDescription("Adds 1 to 100,000 units of a product to the warehouse and returns the new quantity. Simultaneous deliveries are all counted. Roles: Staff or Manager.")
            .RequireAuthorization(Policies.CanManageStock);

        app.MapGet("/products/{productId:guid}/stock", GetProductStock)
            .WithTags("Warehouses and stock")
            .WithSummary("See where a product is stocked")
            .WithDescription("Lists every warehouse, including those with none, with quantity, reserved and available, and the totals across all three. Roles: Website, Staff or Manager.")
            .RequireAuthorization(Policies.CanReserve);
    }

    private static async Task<Ok<List<WarehouseResponse>>> ListWarehouses(
        SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var warehouses = await db.Warehouses
            .AsNoTracking()
            .OrderBy(w => w.Code)
            .Select(w => new WarehouseResponse(w.Id, w.Code, w.Name))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(warehouses);
    }

    private static async Task<Results<Ok<WarehouseStockResponse>, ProblemHttpResult>> GetWarehouseStock(
        string warehouseCode, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var warehouse = await FindWarehouse(db, warehouseCode, cancellationToken);
        if (warehouse is null)
        {
            return WarehouseNotFound(warehouseCode);
        }

        var lines = await (
                from stock in db.StockLevels.AsNoTracking()
                join product in db.Products on stock.ProductId equals product.Id
                where stock.WarehouseId == warehouse.Id
                orderby product.Code
                select new StockLineResponse(product.Code, product.Name, stock.Quantity, stock.Reserved, stock.Quantity - stock.Reserved))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new WarehouseStockResponse(warehouse.Code, warehouse.Name, lines));
    }

    private static async Task<Results<Ok<ProductStockResponse>, NotFound>> GetProductStock(
        Guid productId, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return TypedResults.NotFound();
        }

        // Every warehouse is listed, including those with none, so staff can see where the stock is and where it is not.
        var levels = await db.StockLevels
            .AsNoTracking()
            .Where(s => s.ProductId == productId)
            .ToDictionaryAsync(s => s.WarehouseId, cancellationToken);

        var warehouses = await db.Warehouses.AsNoTracking().OrderBy(w => w.Code).ToListAsync(cancellationToken);
        var lines = warehouses
            .Select(w => levels.TryGetValue(w.Id, out var level)
                ? new ProductStockLineResponse(w.Code, w.Name, level.Quantity, level.Reserved, level.Quantity - level.Reserved)
                : new ProductStockLineResponse(w.Code, w.Name, 0, 0, 0))
            .ToList();

        return TypedResults.Ok(new ProductStockResponse(
            product.Code, lines.Sum(l => l.Quantity), lines.Sum(l => l.Reserved), lines.Sum(l => l.Available), lines));
    }

    private static async Task<Results<Ok<ReceiveStockResponse>, ValidationProblem, ProblemHttpResult>> ReceiveStock(
        string warehouseCode,
        ReceiveStockRequest request,
        ClaimsPrincipal user,
        SupplyGridDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var errors = StockRules.ValidateReceipt(request);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The stock delivery is not valid.");
        }

        var warehouse = await FindWarehouse(db, warehouseCode, cancellationToken);
        if (warehouse is null)
        {
            return WarehouseNotFound(warehouseCode);
        }

        var productCode = ProductRules.NormaliseCode(request.ProductCode);
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Code == productCode, cancellationToken);
        if (product is null)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["productCode"] = [$"No product has code {productCode}."] },
                title: "The stock delivery is not valid.");
        }

        var received = request.Quantity!.Value;

        // The stock and the record of who received it are saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await AddStock(db, warehouse.Id, product.Id, received, cancellationToken);
        db.AuditEntries.Add(new AuditEntry(
            AuditAction.StockReceived, Actor.From(user), clock.GetUtcNow(), $"{received} x {product.Code} into {warehouse.Code}")
        {
            ProductId = product.Id,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var quantity = await db.StockLevels
            .AsNoTracking()
            .Where(s => s.WarehouseId == warehouse.Id && s.ProductId == product.Id)
            .Select(s => s.Quantity)
            .SingleAsync(cancellationToken);

        return TypedResults.Ok(new ReceiveStockResponse(warehouse.Code, product.Code, received, quantity));
    }

    // Adds to the stock level in one SQL statement (Quantity = Quantity + n), so two deliveries
    // arriving at the same moment are both counted. Reading the number, adding in C# and saving
    // it back would lose one of them.
    private static async Task AddStock(
        SupplyGridDbContext db, Guid warehouseId, Guid productId, int received, CancellationToken cancellationToken)
    {
        var updated = await IncreaseExisting(db, warehouseId, productId, received, cancellationToken);
        if (updated > 0)
        {
            return;
        }

        // First delivery of this product to this warehouse: create its stock level.
        db.StockLevels.Add(new StockLevel(warehouseId, productId, received));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Another first delivery created the row a moment ago. Add to it instead.
            db.ChangeTracker.Clear();
            await IncreaseExisting(db, warehouseId, productId, received, cancellationToken);
        }
    }

    private static Task<int> IncreaseExisting(
        SupplyGridDbContext db, Guid warehouseId, Guid productId, int received, CancellationToken cancellationToken) =>
        db.StockLevels
            .Where(s => s.WarehouseId == warehouseId && s.ProductId == productId)
            .ExecuteUpdateAsync(s => s.SetProperty(level => level.Quantity, level => level.Quantity + received), cancellationToken);

    private static Task<Warehouse?> FindWarehouse(SupplyGridDbContext db, string warehouseCode, CancellationToken cancellationToken)
    {
        var code = warehouseCode.Trim().ToUpperInvariant();
        return db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Code == code, cancellationToken);
    }

    private static ProblemHttpResult WarehouseNotFound(string warehouseCode) =>
        TypedResults.Problem(
            title: "Warehouse not found.",
            detail: $"No warehouse has code {warehouseCode.Trim().ToUpperInvariant()}. Use GET /warehouses to see the codes.",
            statusCode: StatusCodes.Status404NotFound);
}
