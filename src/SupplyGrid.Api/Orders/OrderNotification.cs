using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SupplyGrid.Api.Orders;

// The message a customer would receive about their order. The prototype saves it instead of sending an email.
public class OrderNotification
{
    // Used by Entity Framework when it reads a notification from the database.
    private OrderNotification()
    {
    }

    public OrderNotification(OrderEvent orderEvent, string message, DateTimeOffset createdAt)
    {
        Id = Guid.CreateVersion7();
        EventId = orderEvent.Id;
        OrderId = orderEvent.OrderId;
        Type = orderEvent.Type;
        OccurredAt = orderEvent.OccurredAt;
        Message = message;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid EventId { get; private set; }

    public Guid OrderId { get; private set; }

    public OrderEventType Type { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string Message { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static string MessageFor(OrderEventType type, string customerReference) => type switch
    {
        OrderEventType.Placed => $"We have received your order {customerReference}.",
        OrderEventType.Confirmed => $"Your order {customerReference} is confirmed.",
        OrderEventType.Dispatched => $"Your order {customerReference} has been dispatched.",
        OrderEventType.Cancelled => $"Your order {customerReference} has been cancelled.",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No message exists for this event."),
    };
}

public class OrderNotificationConfiguration : IEntityTypeConfiguration<OrderNotification>
{
    public void Configure(EntityTypeBuilder<OrderNotification> notification)
    {
        notification.ToTable("OrderNotifications");
        notification.HasKey(n => n.Id);
        notification.Property(n => n.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        notification.Property(n => n.Message).HasMaxLength(200).IsRequired();

        // One notification per event, whatever happens: SQL Server refuses a second one.
        notification.HasIndex(n => n.EventId).IsUnique();
        notification.HasIndex(n => new { n.OrderId, n.OccurredAt });

        notification.HasOne<OrderEvent>().WithMany().HasForeignKey(n => n.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}
