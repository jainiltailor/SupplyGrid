using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Api.Database;

public class SupplyGridDbContext(DbContextOptions<SupplyGridDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StockLevel> StockLevels => Set<StockLevel>();

    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration in this project, such as ProductConfiguration.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SupplyGridDbContext).Assembly);
    }
}
