using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Api.Orders;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> order)
    {
        order.ToTable("Orders");
        order.HasKey(o => o.Id);
        order.Property(o => o.CustomerReference).HasMaxLength(OrderRules.MaxCustomerReferenceLength).IsRequired();
        order.Property(o => o.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        // Staff look for orders by status, such as every confirmed order waiting to be dispatched.
        order.HasIndex(o => new { o.Status, o.PlacedAt });

        order.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
        order.Navigation(o => o.Lines).HasField("lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> line)
    {
        line.ToTable("OrderLines", table => table.HasCheckConstraint("CK_OrderLines_Quantity_Positive", "[Quantity] > 0"));
        line.HasKey(l => l.Id);

        // A reservation can be in one order only. Even if two orders race for it, SQL Server keeps one.
        line.HasIndex(l => l.ReservationId).IsUnique();
        line.HasIndex(l => new { l.OrderId, l.LineNumber }).IsUnique();

        line.HasOne<Reservation>().WithMany().HasForeignKey(l => l.ReservationId).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<Warehouse>().WithMany().HasForeignKey(l => l.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
