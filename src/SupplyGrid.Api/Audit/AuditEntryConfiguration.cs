using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Audit;

public class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    // Created in the AddAuditLog migration. Entity Framework needs to know that the table has a trigger.
    public const string OnlyAddTrigger = "TR_AuditEntries_OnlyAdd";

    public void Configure(EntityTypeBuilder<AuditEntry> entry)
    {
        entry.ToTable("AuditEntries", table => table.HasTrigger(OnlyAddTrigger));
        entry.HasKey(e => e.Id);
        entry.Property(e => e.Action).HasConversion<string>().HasMaxLength(30).IsRequired();
        entry.Property(e => e.ActorId).HasMaxLength(Actor.MaxIdLength).IsRequired();
        entry.Property(e => e.ActorName).HasMaxLength(Actor.MaxNameLength).IsRequired();
        entry.Property(e => e.Details).HasMaxLength(AuditEntry.MaxDetailsLength).IsRequired();
        entry.Property(e => e.ProductId);
        entry.Property(e => e.ReservationId);
        entry.Property(e => e.OrderId);

        // No foreign keys: the history stays even if the thing it describes is one day deleted.
        entry.HasIndex(e => e.ProductId);
        entry.HasIndex(e => e.OrderId);
    }
}
