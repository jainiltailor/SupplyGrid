using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests.Database;

public class ReservationExpiryTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task An_expired_reservation_gives_its_stock_back()
    {
        await StockAsync(10);
        var reservation = await ReserveAsync(4);

        var released = await ReleaseExpiredAsync(reservation.ExpiresAt);

        Assert.Equal(1, released);
        var after = (await Client.GetFromJsonAsync<ReservationResponse>($"/reservations/{reservation.Id}"))!;
        Assert.Equal("Expired", after.Status);
        Assert.NotNull(after.ReleasedAt);
        Assert.Equal(0, await ReservedAsync());
    }

    [Fact]
    public async Task Only_reservations_whose_time_has_run_out_are_released()
    {
        await StockAsync(20);
        var older = await ReserveAsync(3);
        await Task.Delay(20);
        var newer = await ReserveAsync(5);

        // A moment between the two expiry times: the older one has run out, the newer one has not.
        var released = await ReleaseExpiredAsync(older.ExpiresAt + (newer.ExpiresAt - older.ExpiresAt) / 2);

        Assert.Equal(1, released);
        Assert.Equal("Expired", await StatusAsync(older.Id));
        Assert.Equal("Active", await StatusAsync(newer.Id));
        Assert.Equal(5, await ReservedAsync());
    }

    [Fact]
    public async Task A_reservation_released_by_the_customer_is_not_given_back_again_when_it_expires()
    {
        await StockAsync(10);
        var released = await ReserveAsync(4);
        await ReserveAsync(5);
        await Client.PostAsync($"/reservations/{released.Id}/release", null);

        var expired = await ReleaseExpiredAsync(released.ExpiresAt - TimeSpan.FromSeconds(1));

        Assert.Equal(0, expired);
        Assert.Equal("Released", await StatusAsync(released.Id));
        Assert.Equal(5, await ReservedAsync());
    }

    [Fact]
    public async Task Releasing_an_expired_reservation_changes_nothing()
    {
        await StockAsync(10);
        var reservation = await ReserveAsync(4);
        await ReserveAsync(5);
        await ReleaseExpiredAsync(reservation.ExpiresAt);

        var response = await Client.PostAsync($"/reservations/{reservation.Id}/release", null);

        Assert.Equal("Expired", (await response.Content.ReadFromJsonAsync<ReservationResponse>())!.Status);
        Assert.Equal(5, await ReservedAsync());
    }

    // A customer releasing at the very moment the reservation expires must not get the stock back twice.
    [Fact]
    public async Task A_release_and_an_expiry_at_the_same_moment_give_the_stock_back_once()
    {
        await StockAsync(10);
        var reservation = await ReserveAsync(4);
        await ReserveAsync(5);

        var releases = Enumerable.Range(0, 10).Select(_ => Client.PostAsync($"/reservations/{reservation.Id}/release", null));
        var expiries = Enumerable.Range(0, 10).Select(_ => ReleaseExpiredAsync(reservation.ExpiresAt));
        await Task.WhenAll(releases.Cast<Task>().Concat(expiries));

        Assert.Contains(await StatusAsync(reservation.Id), new[] { "Released", "Expired" });
        Assert.Equal(5, await ReservedAsync());
    }

    // The real background service, running inside the API, releases a reservation without anyone asking.
    [Fact]
    public async Task The_background_service_releases_expired_reservations_by_itself()
    {
        await StockAsync(10);
        await using var api = Database.Api.WithWebHostBuilder(builder => builder.UseSetting("Reservations:CheckEvery", "00:00:01"));
        using var client = api.CreateClient().LogInAs("Website");
        var reservation = (await (await client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity = 4 }))
            .Content.ReadFromJsonAsync<ReservationResponse>())!;

        // Makes the reservation run out now, instead of waiting 15 minutes.
        await Database.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE Reservations SET ExpiresAt = DATEADD(second, -1, SYSDATETIMEOFFSET()) WHERE Id = {reservation.Id}"));

        var status = "Active";
        for (var attempt = 0; attempt < 50 && status == "Active"; attempt++)
        {
            await Task.Delay(200);
            status = await StatusAsync(reservation.Id);
        }

        Assert.Equal("Expired", status);
        Assert.Equal(0, await ReservedAsync());
    }

    private Task<int> ReleaseExpiredAsync(DateTimeOffset now) =>
        Database.WithDbAsync(db => ReservationRelease.ReleaseExpiredAsync(db, now, CancellationToken.None));

    private async Task StockAsync(int quantity)
    {
        await CreateProductAsync("MUG-001");
        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity })).EnsureSuccessStatusCode();
    }

    private async Task<ReservationResponse> ReserveAsync(int quantity)
    {
        var response = await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ReservationResponse>())!;
    }

    private Task<string> StatusAsync(Guid id) =>
        Database.WithDbAsync(db => db.Reservations.Where(r => r.Id == id).Select(r => r.Status.ToString()).SingleAsync());

    private Task<int> ReservedAsync() =>
        Database.WithDbAsync(db => db.StockLevels.Select(s => s.Reserved).SingleAsync());
}
