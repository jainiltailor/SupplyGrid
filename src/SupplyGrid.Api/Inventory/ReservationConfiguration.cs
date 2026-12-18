using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Api.Inventory;

public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> reservation)
    {
        reservation.ToTable("Reservations", table =>
            table.HasCheckConstraint("CK_Reservations_Quantity_Positive", "[Quantity] > 0"));

        reservation.HasKey(r => r.Id);

        // Stored as text, such as "Active", so the table is readable in SQL without a lookup.
        reservation.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        // Finds the active reservations that have run out of time, oldest first.
        reservation.HasIndex(r => new { r.Status, r.ExpiresAt });

        reservation.HasOne<Warehouse>().WithMany().HasForeignKey(r => r.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        reservation.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
