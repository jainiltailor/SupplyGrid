using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Orders;

namespace SupplyGrid.Tests.Database;

// A worker can stop at any moment: a crash, a restart or a new release. No event may be lost,
// and no customer may be told the same thing twice.
public class WorkerRecoveryTests(SqlServerFixture database) : WorkerTestBase(database)
{
    [Fact]
    public async Task An_event_is_taken_over_when_its_worker_stops_after_starting_it()
    {
        var order = await PlacedOrderAsync();
        var orderEvent = await SingleEventAsync();

        // The first worker takes the event and then stops: it never finishes.
        Assert.NotNull(await AsWorkerAsync(worker => worker.TryClaimAsync(orderEvent.Id, CancellationToken.None)));

        // Until the lock runs out, the event might still be in progress, so nobody else touches it.
        Clock.Advance(OrderEventProcessor.LockFor - TimeSpan.FromSeconds(1));
        Assert.Equal(0, await ProcessAsync());
        Assert.Empty(await NotificationsAsync(order.Id));

        Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await ProcessAsync());
        Assert.Single(await NotificationsAsync(order.Id));
        Assert.Equal(2, (await SingleEventAsync()).Attempts);
    }

    // The worker is stopped while it is saving the notification: half-finished work must disappear.
    [Fact]
    public async Task A_worker_stopped_while_saving_leaves_nothing_half_done()
    {
        var order = await PlacedOrderAsync();
        using var stop = new CancellationTokenSource();

        await Database.WithDbAsync(async db =>
        {
            // Holding a lock on the table makes the worker wait in the middle of its work.
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("DELETE FROM OrderNotifications WITH (TABLOCKX, HOLDLOCK) WHERE 1 = 0");

            var work = AsWorkerAsync(worker => worker.ProcessWaitingAsync(stop.Token));
            await Task.Delay(TimeSpan.FromSeconds(1));
            Assert.False(work.IsCompleted);
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<Exception>(() => work);
            return true;
        });

        var stopped = await SingleEventAsync();
        Assert.Equal(1, stopped.Attempts);
        Assert.Null(stopped.ProcessedAt);
        Assert.Empty(await NotificationsAsync(order.Id));

        Clock.Advance(OrderEventProcessor.LockFor);
        Assert.Equal(1, await ProcessAsync());
        Assert.Single(await NotificationsAsync(order.Id));
    }

    // A worker that was only slow wakes up after another one has taken over.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_worker_that_was_too_slow_cannot_finish_an_event_another_took_over(bool secondHasFinished)
    {
        var order = await PlacedOrderAsync();
        var orderEvent = await SingleEventAsync();
        var slow = (await AsWorkerAsync(worker => worker.TryClaimAsync(orderEvent.Id, CancellationToken.None)))!;
        Clock.Advance(OrderEventProcessor.LockFor);
        var second = (await AsWorkerAsync(worker => worker.TryClaimAsync(orderEvent.Id, CancellationToken.None)))!;

        if (secondHasFinished)
        {
            Assert.True(await AsWorkerAsync(worker => worker.TryFinishAsync(second, CancellationToken.None)));
        }

        Assert.False(await AsWorkerAsync(worker => worker.TryFinishAsync(slow, CancellationToken.None)));

        if (!secondHasFinished)
        {
            Assert.True(await AsWorkerAsync(worker => worker.TryFinishAsync(second, CancellationToken.None)));
        }

        Assert.Single(await NotificationsAsync(order.Id));
    }
}
