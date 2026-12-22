using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Monitoring;

namespace SupplyGrid.Api.Orders;

// Turns order events into customer notifications. Several workers can run it at once, and any of them
// can stop at any moment, without an event being lost or a customer being notified twice.
public class OrderEventProcessor(SupplyGridDbContext db, TimeProvider clock, ILogger<OrderEventProcessor> logger)
{
    // How long a worker has to finish an event before another worker may take it over.
    public static readonly TimeSpan LockFor = TimeSpan.FromSeconds(30);

    // After this many attempts an event is left alone. It stays in the table with its last error.
    public const int MaxAttempts = 5;

    private const int BatchSize = 20;

    private static readonly Counter<long> Processed = TelemetrySetup.Meter.CreateCounter<long>(
        "supplygrid.order_events.processed", description: "Order events turned into notifications.");

    private static readonly Counter<long> Failed = TelemetrySetup.Meter.CreateCounter<long>(
        "supplygrid.order_events.failed", description: "Attempts to handle an order event that failed.");

    // Handles the events that are waiting, oldest first, and returns how many it finished.
    public async Task<int> ProcessWaitingAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var waiting = await db.OrderEvents.AsNoTracking()
            .Where(e => e.ProcessedAt == null && e.Attempts < MaxAttempts && (e.LockedUntil == null || e.LockedUntil <= now))
            .OrderBy(e => e.OccurredAt)
            .Select(e => e.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        var finished = 0;
        foreach (var id in waiting)
        {
            if (await TryClaimAsync(id, cancellationToken) is { } claimed && await TryFinishAsync(claimed, cancellationToken))
            {
                finished++;
            }
        }

        return finished;
    }

    // Takes the event for this worker, in one SQL statement, so two workers cannot both take it.
    // Returns null if another worker has it or it is already done.
    public async Task<OrderEvent?> TryClaimAsync(Guid id, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var lockedUntil = now + LockFor;

        // The claim and the read share a transaction, so the attempt number read is the one this worker wrote.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claimed = await db.OrderEvents
            .Where(e => e.Id == id && e.ProcessedAt == null && e.Attempts < MaxAttempts && (e.LockedUntil == null || e.LockedUntil <= now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.LockedUntil, lockedUntil)
                .SetProperty(e => e.Attempts, e => e.Attempts + 1), cancellationToken);
        var orderEvent = claimed == 1
            ? await db.OrderEvents.AsNoTracking().SingleAsync(e => e.Id == id, cancellationToken)
            : null;
        await transaction.CommitAsync(cancellationToken);

        return orderEvent;
    }

    // Saves the notification and marks the event as done. Returns false if it failed or was taken over.
    public async Task<bool> TryFinishAsync(OrderEvent claimed, CancellationToken cancellationToken)
    {
        // Each event is its own trace, with its database calls inside, so a slow or failing event can be found.
        using var activity = TelemetrySetup.Activities.StartActivity("Handle order event");
        activity?.SetTag("supplygrid.event.id", claimed.Id);
        activity?.SetTag("supplygrid.event.type", claimed.Type.ToString());
        activity?.SetTag("supplygrid.order.id", claimed.OrderId);
        activity?.SetTag("supplygrid.event.attempt", claimed.Attempts);
        try
        {
            var finished = await FinishAsync(claimed, cancellationToken);
            if (finished)
            {
                Processed.Add(1, new KeyValuePair<string, object?>("type", claimed.Type.ToString()));
            }

            return finished;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            activity?.AddException(exception);
            Failed.Add(1, new KeyValuePair<string, object?>("type", claimed.Type.ToString()));
            // One bad event must not stop the others. It is tried again when its lock runs out.
            db.ChangeTracker.Clear();
            await RecordFailureAsync(claimed, exception, cancellationToken);
            return false;
        }
    }

    private async Task<bool> FinishAsync(OrderEvent claimed, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Only the latest attempt may finish the event. A worker that was stuck for longer than its lock
        // finds a higher attempt number here and stops, because another worker has taken the event over.
        var done = await db.OrderEvents
            .Where(e => e.Id == claimed.Id && e.ProcessedAt == null && e.Attempts == claimed.Attempts)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.ProcessedAt, now)
                .SetProperty(e => e.LockedUntil, (DateTimeOffset?)null)
                .SetProperty(e => e.LastError, (string?)null), cancellationToken);
        if (done == 0)
        {
            return false;
        }

        var reference = await db.Orders.Where(o => o.Id == claimed.OrderId).Select(o => o.CustomerReference).SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Order {claimed.OrderId} does not exist.");

        // Same transaction as marking the event done: both are saved, or neither is.
        db.OrderNotifications.Add(new OrderNotification(claimed, OrderNotification.MessageFor(claimed.Type, reference), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task RecordFailureAsync(OrderEvent claimed, Exception exception, CancellationToken cancellationToken)
    {
        if (claimed.Attempts >= MaxAttempts)
        {
            logger.LogError(exception, "Order event {EventId} failed {Attempts} times and will not be tried again", claimed.Id, claimed.Attempts);
        }
        else
        {
            logger.LogWarning(exception, "Order event {EventId} failed on attempt {Attempts} and will be tried again", claimed.Id, claimed.Attempts);
        }

        var error = exception.Message.Length <= OrderEventConfiguration.MaxErrorLength
            ? exception.Message
            : exception.Message[..OrderEventConfiguration.MaxErrorLength];
        await db.OrderEvents
            .Where(e => e.Id == claimed.Id && e.ProcessedAt == null && e.Attempts == claimed.Attempts)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.LastError, error), cancellationToken);
    }
}
