using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Audit;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Api.Database;

public class SupplyGridDbContext(DbContextOptions<SupplyGridDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StockLevel> StockLevels => Set<StockLevel>();

    public DbSet<Reservation> Reservations => Set<Reservation>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();

    public DbSet<OrderEvent> OrderEvents => Set<OrderEvent>();

    public DbSet<OrderNotification> OrderNotifications => Set<OrderNotification>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration in this project, such as ProductConfiguration.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SupplyGridDbContext).Assembly);
    }
}
