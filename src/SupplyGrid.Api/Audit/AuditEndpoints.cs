using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Orders;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Audit;

public record AuditEntryResponse(
    long Id, DateTimeOffset OccurredAt, string Action, string ActorId, string ActorName, string Details, Guid? ReservationId, Guid? OrderId);

public static class AuditEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaxLimit = 200;

    public static void MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/audit", ListEntries)
            .WithTags("Audit log")
            .RequireAuthorization(Policies.CanReadAuditLog)
            .WithSummary("See who changed what, and when")
            .WithDescription("Every change to the catalogue, the stock and orders, newest first. Filter with orderId or productCode, which also finds the orders that contain the product. Returns 50 entries, or set limit from 1 to 200. For older entries, send the last id you received as before. Returns 400 for an unknown product code or an invalid limit. Role: Manager.");
    }

    private static async Task<Results<Ok<List<AuditEntryResponse>>, ValidationProblem>> ListEntries(
        SupplyGridDbContext db, CancellationToken cancellationToken, Guid? orderId, string? productCode, long? before, int limit = DefaultLimit)
    {
        if (limit is < 1 or > MaxLimit)
        {
            return Invalid("limit", $"Limit must be 1 to {MaxLimit}.");
        }

        var entries = db.AuditEntries.AsNoTracking();
        if (orderId is not null)
        {
            entries = entries.Where(e => e.OrderId == orderId);
        }

        if (productCode is not null)
        {
            var code = ProductRules.NormaliseCode(productCode);
            var productId = await db.Products.Where(p => p.Code == code).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(cancellationToken);
            if (productId is null)
            {
                return Invalid("productCode", $"No product has code {code}.");
            }

            // An order entry covers all of its lines, so it belongs to the history of each product in the order.
            entries = entries.Where(e => e.ProductId == productId
                || db.Set<OrderLine>().Any(line => line.OrderId == e.OrderId && line.ProductId == productId));
        }

        if (before is not null)
        {
            entries = entries.Where(e => e.Id < before);
        }

        return TypedResults.Ok(await entries
            .OrderByDescending(e => e.Id)
            .Take(limit)
            .Select(e => new AuditEntryResponse(
                e.Id, e.OccurredAt, e.Action.ToString(), e.ActorId, e.ActorName, e.Details, e.ReservationId, e.OrderId))
            .ToListAsync(cancellationToken));
    }

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { [field] = [message] }, title: "The audit log request is not valid.");
}
