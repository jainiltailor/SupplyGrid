using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SupplyGrid.Api.Orders;

public class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> key)
    {
        key.ToTable("IdempotencyKeys");
        key.HasKey(k => k.Id);
        key.Property(k => k.Owner).HasMaxLength(IdempotencyRules.MaxOwnerLength).IsRequired();
        key.Property(k => k.Key).HasMaxLength(IdempotencyRules.MaxKeyLength).IsRequired();
        key.Property(k => k.RequestFingerprint).HasMaxLength(64).IsFixedLength().IsRequired();

        // One row per caller and key. Two requests with the same key at the same moment cannot both insert
        // a row: SQL Server makes the second wait for the first, then refuses it as a duplicate.
        key.HasIndex(k => new { k.Owner, k.Key }).IsUnique();

        key.HasOne<Order>().WithMany().HasForeignKey(k => k.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}
