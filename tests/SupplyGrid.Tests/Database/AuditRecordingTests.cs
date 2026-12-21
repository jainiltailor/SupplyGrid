using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Audit;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Orders;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests.Database;

// Every change to the catalogue, the stock or an order records who made it and when.
public class AuditRecordingTests(SqlServerFixture database) : OrderTestBase(database)
{
    private HttpClient As(string name, string role) => Database.Api.CreateClient().LogInAsPerson(name, role);

    private Task<List<AuditEntry>> EntriesAsync() =>
        Database.WithDbAsync(db => db.AuditEntries.AsNoTracking().OrderBy(e => e.Id).ToListAsync());

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    [Fact]
    public async Task Every_kind_of_change_records_who_and_when()
    {
        using var manager = As("Maya Manager", "Manager");
        using var staff = As("Sam Staff", "Staff");
        using var website = As("Website", "Website");
        async Task<ReservationResponse> Reserve(int quantity) => await ReadAsync<ReservationResponse>(
            await website.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity }));
        async Task<OrderResponse> Place(string customerReference, Guid reservationId) => await ReadAsync<OrderResponse>(
            await website.PostAsJsonAsync("/orders", new { customerReference, reservationIds = new[] { reservationId } }));
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        await ReadAsync<object>(await manager.PostAsJsonAsync("/products", new { code = "MUG-001", name = "Stoneware mug", price = 12.5m }));
        await ReadAsync<object>(await staff.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 10 }));
        var released = await Reserve(1);
        await ReadAsync<object>(await website.PostAsync($"/reservations/{released.Id}/release", null));
        var sent = await Place("WEB-1", (await Reserve(2)).Id);
        await ReadAsync<object>(await website.PostAsync($"/orders/{sent.Id}/confirm", null));
        await ReadAsync<object>(await staff.PostAsync($"/orders/{sent.Id}/dispatch", null));
        var cancelled = await Place("WEB-2", (await Reserve(3)).Id);
        await ReadAsync<object>(await manager.PostAsync($"/orders/{cancelled.Id}/cancel", null));
        var expired = await Reserve(4);
        await Database.WithDbAsync(db => ReservationRelease.ReleaseExpiredAsync(db, expired.ExpiresAt, CancellationToken.None));

        var entries = await EntriesAsync();
        Assert.Equal(
            [
                (AuditAction.ProductCreated, "Maya Manager", "MUG-001, Stoneware mug, price 12.50"),
                (AuditAction.StockReceived, "Sam Staff", "10 x MUG-001 into NTH"),
                (AuditAction.StockReserved, "Website", "1 x MUG-001 in NTH"),
                (AuditAction.ReservationReleased, "Website", "1 x MUG-001 in NTH"),
                (AuditAction.StockReserved, "Website", "2 x MUG-001 in NTH"),
                (AuditAction.OrderPlaced, "Website", "WEB-1: 2 x MUG-001 from NTH"),
                (AuditAction.OrderConfirmed, "Website", "WEB-1: 2 x MUG-001 from NTH"),
                (AuditAction.OrderDispatched, "Sam Staff", "WEB-1: 2 x MUG-001 from NTH"),
                (AuditAction.StockReserved, "Website", "3 x MUG-001 in NTH"),
                (AuditAction.OrderPlaced, "Website", "WEB-2: 3 x MUG-001 from NTH"),
                (AuditAction.OrderCancelled, "Maya Manager", "WEB-2: 3 x MUG-001 from NTH"),
                (AuditAction.StockReserved, "Website", "4 x MUG-001 in NTH"),
                (AuditAction.ReservationExpired, "SupplyGrid", "4 x MUG-001 in NTH"),
            ],
            entries.Select(e => (e.Action, e.ActorName, e.Details)));

        // A new action added to the list must also be added to this story.
        Assert.Equal(Enum.GetValues<AuditAction>(), entries.Select(e => e.Action).Distinct().Order());
        Assert.All(entries.SkipLast(1), e => Assert.InRange(e.OccurredAt, before, DateTimeOffset.UtcNow.AddSeconds(5)));
        Assert.Equal(expired.ExpiresAt, entries[^1].OccurredAt);
        Assert.All(entries, e => Assert.NotEmpty(e.ActorId));
    }

    [Fact]
    public async Task Reading_refused_and_repeated_requests_record_nothing()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        var order = await PlaceOrderAsync(reservation.Id);
        await Client.PostAsync($"/orders/{order.Id}/confirm", null);
        var before = (await EntriesAsync()).Count;

        await Client.GetAsync("/warehouses/NTH/stock");
        await Client.GetAsync($"/orders/{order.Id}");
        await Client.PostAsync($"/orders/{order.Id}/confirm", null);
        await Client.PostAsync($"/reservations/{reservation.Id}/release", null);
        Assert.Equal(HttpStatusCode.Conflict, (await PlaceAsync(reservation.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity = 99 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client.PostAsJsonAsync("/products", new { code = "MUG-001", name = "Again", price = 1 })).StatusCode);

        Assert.Equal(before, (await EntriesAsync()).Count);
    }

    [Fact]
    public async Task Simultaneous_deliveries_are_each_recorded()
    {
        await CreateProductAsync("MUG-001");

        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ =>
            Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 2 })));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal((60, 0), await StockOfAsync("MUG-001"));
        Assert.Equal(30, (await EntriesAsync()).Count(e => e.Action == AuditAction.StockReceived));
    }

    // If who made a change cannot be saved, the change must not happen either.
    [Fact]
    public async Task A_change_that_cannot_be_recorded_is_undone()
    {
        await StockAsync("MUG-001", 10);
        var active = await ReserveAsync("MUG-001", 1);
        var placed = await PlaceOrderAsync((await ReserveAsync("MUG-001", 2)).Id);
        var confirmed = await PlaceOrderAsync((await ReserveAsync("MUG-001", 3)).Id);
        await Client.PostAsync($"/orders/{confirmed.Id}/confirm", null);
        var entries = (await EntriesAsync()).Count;
        var events = await Database.WithDbAsync(db => db.OrderEvents.CountAsync());

        await ExecuteAsync("ALTER TABLE AuditEntries WITH NOCHECK ADD CONSTRAINT CK_Test_RefuseAll CHECK (1 = 0)");
        try
        {
            HttpResponseMessage[] responses =
            [
                await Client.PostAsJsonAsync("/products", new { code = "BOWL-001", name = "Bowl", price = 1 }),
                await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 5 }),
                await Client.PostAsJsonAsync("/warehouses/STH/stock", new { productCode = "MUG-001", quantity = 5 }),
                await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity = 1 }),
                await Client.PostAsync($"/reservations/{active.Id}/release", null),
                await PlaceAsync(active.Id),
                await Client.PostAsync($"/orders/{placed.Id}/confirm", null),
                await Client.PostAsync($"/orders/{placed.Id}/cancel", null),
                await Client.PostAsync($"/orders/{confirmed.Id}/dispatch", null),
            ];
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode));
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE AuditEntries DROP CONSTRAINT CK_Test_RefuseAll");
        }

        Assert.Equal((10, 6), await StockOfAsync("MUG-001"));
        Assert.Equal("Active", await ReservationStatusAsync(active.Id));
        Assert.Equal("Placed", (await Client.GetFromJsonAsync<OrderResponse>($"/orders/{placed.Id}"))!.Status);
        Assert.Equal("Confirmed", (await Client.GetFromJsonAsync<OrderResponse>($"/orders/{confirmed.Id}"))!.Status);
        Assert.Equal(1, await Database.WithDbAsync(db => db.Products.CountAsync()));
        Assert.Equal(1, await Database.WithDbAsync(db => db.StockLevels.CountAsync()));
        Assert.Equal(2, await Database.WithDbAsync(db => db.Orders.CountAsync()));
        Assert.Equal(events, await Database.WithDbAsync(db => db.OrderEvents.CountAsync()));
        Assert.Equal(entries, (await EntriesAsync()).Count);
    }

    [Theory]
    [InlineData("UPDATE AuditEntries SET ActorName = 'Someone else'")]
    [InlineData("DELETE FROM AuditEntries")]
    public async Task The_database_refuses_to_change_or_delete_entries(string sql)
    {
        await CreateProductAsync("MUG-001");

        var error = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(sql));

        Assert.Equal("Audit entries cannot be changed or deleted.", error.Message);
        Assert.Equal("Test user", Assert.Single(await EntriesAsync()).ActorName);
    }

    private Task<int> ExecuteAsync(string sql) => Database.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql));
}
