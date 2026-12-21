using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Audit;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Inventory;

// Gives a reservation's units back. Used both when a customer releases a reservation and when it
// expires, so the two can never both give the same units back.
public static class ReservationRelease
{
    // How many expired reservations are released in one pass before looking for more.
    private const int BatchSize = 100;

    // Changes an active reservation to released or expired and gives its units back, in one transaction.
    // Returns false if it was no longer active, for example because it was already released or expired.
    public static async Task<bool> TryReleaseAsync(
        SupplyGridDbContext db, Reservation reservation, ReservationStatus newStatus, Actor actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Only an active reservation can change, and SQL Server lets exactly one request make that change.
        // If a release and an expiry happen at the same moment, the second updates nothing, so the units
        // are given back once.
        var changed = await db.Reservations
            .Where(r => r.Id == reservation.Id && r.Status == ReservationStatus.Active)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, newStatus).SetProperty(r => r.ReleasedAt, now),
                cancellationToken);

        if (changed == 1)
        {
            await db.StockLevels
                .Where(s => s.WarehouseId == reservation.WarehouseId && s.ProductId == reservation.ProductId)
                .ExecuteUpdateAsync(s => s.SetProperty(level => level.Reserved, level => level.Reserved - reservation.Quantity), cancellationToken);

            var warehouseCode = await db.Warehouses.Where(w => w.Id == reservation.WarehouseId).Select(w => w.Code).SingleAsync(cancellationToken);
            var productCode = await db.Products.Where(p => p.Id == reservation.ProductId).Select(p => p.Code).SingleAsync(cancellationToken);
            db.AuditEntries.Add(new AuditEntry(
                newStatus == ReservationStatus.Expired ? AuditAction.ReservationExpired : AuditAction.ReservationReleased,
                actor,
                now,
                $"{reservation.Quantity} x {productCode} in {warehouseCode}")
            {
                ProductId = reservation.ProductId,
                ReservationId = reservation.Id,
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changed == 1;
    }

    // Releases every active reservation whose time ran out at or before now. Returns how many it released.
    public static async Task<int> ReleaseExpiredAsync(SupplyGridDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var released = 0;
        while (true)
        {
            var expired = await db.Reservations
                .AsNoTracking()
                .Where(r => r.Status == ReservationStatus.Active && r.ExpiresAt <= now)
                .OrderBy(r => r.ExpiresAt)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            foreach (var reservation in expired)
            {
                if (await TryReleaseAsync(db, reservation, ReservationStatus.Expired, Actor.System, now, cancellationToken))
                {
                    released++;
                }
            }

            if (expired.Count < BatchSize)
            {
                return released;
            }
        }
    }
}
