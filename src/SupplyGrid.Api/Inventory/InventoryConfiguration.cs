using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Api.Inventory;

public class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> warehouse)
    {
        warehouse.ToTable("Warehouses");
        warehouse.HasKey(w => w.Id);
        warehouse.Property(w => w.Code).HasMaxLength(10).IsRequired();
        warehouse.Property(w => w.Name).HasMaxLength(100).IsRequired();
        warehouse.HasIndex(w => w.Code).IsUnique();

        warehouse.HasData(Warehouse.All);
    }
}

public class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public const string QuantityNeverBelowZero = "CK_StockLevels_Quantity_NotNegative";
    public const string ReservedNeverBelowZero = "CK_StockLevels_Reserved_NotNegative";
    public const string ReservedNeverAboveQuantity = "CK_StockLevels_Reserved_NotAboveQuantity";

    public void Configure(EntityTypeBuilder<StockLevel> stock)
    {
        // The last line of defence: SQL Server refuses any insert or update that would leave a
        // stock level below zero, whatever code, script or person tries it. Reservations in task 6
        // take stock away, so this guarantees a bug there fails loudly instead of overselling.
        // The same goes for reservations: SQL Server refuses to reserve more than the warehouse holds,
        // so even a bug in the reservation code cannot promise stock that does not exist.
        stock.ToTable("StockLevels", table =>
        {
            table.HasCheckConstraint(QuantityNeverBelowZero, "[Quantity] >= 0");
            table.HasCheckConstraint(ReservedNeverBelowZero, "[Reserved] >= 0");
            table.HasCheckConstraint(ReservedNeverAboveQuantity, "[Reserved] <= [Quantity]");
        });

        // One row per warehouse and product: the pair is the key, so a second row for the same pair is refused.
        stock.HasKey(s => new { s.WarehouseId, s.ProductId });

        stock.HasOne<Warehouse>().WithMany().HasForeignKey(s => s.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        stock.HasOne<Product>().WithMany().HasForeignKey(s => s.ProductId).OnDelete(DeleteBehavior.Restrict);

        // Finds every warehouse that holds a product, for GET /products/{id}/stock.
        stock.HasIndex(s => s.ProductId);
    }
}
