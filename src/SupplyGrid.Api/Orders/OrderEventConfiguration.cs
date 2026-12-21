using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SupplyGrid.Api.Orders;

public class OrderEventConfiguration : IEntityTypeConfiguration<OrderEvent>
{
    public const int MaxErrorLength = 500;

    public void Configure(EntityTypeBuilder<OrderEvent> orderEvent)
    {
        orderEvent.ToTable("OrderEvents");
        orderEvent.HasKey(e => e.Id);
        orderEvent.Property(e => e.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        orderEvent.Property(e => e.LastError).HasMaxLength(MaxErrorLength);

        // The worker looks for events that are not processed yet, oldest first.
        orderEvent.HasIndex(e => new { e.ProcessedAt, e.OccurredAt });
        orderEvent.HasIndex(e => e.OrderId);
    }
}
