using System.Net.Http.Json;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Database;

// The time limit end to end: a reservation made through the API holds its stock for exactly 15 minutes.
public class ReservationTimeLimitTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task A_reservation_is_held_for_14_minutes_59_seconds_and_released_at_15_minutes()
    {
        await CreateProductAsync("MUG-001");
        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode = "MUG-001", quantity = 10 })).EnsureSuccessStatusCode();
        var reservation = (await (await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity = 4 }))
            .Content.ReadFromJsonAsync<ReservationResponse>())!;

        var atFourteenFiftyNine = await ReleaseExpiredAsync(reservation.CreatedAt + new TimeSpan(0, 14, 59));
        Assert.Equal(0, atFourteenFiftyNine);
        Assert.Equal("Active", await StatusAsync(reservation.Id));

        var atFifteen = await ReleaseExpiredAsync(reservation.CreatedAt + TimeSpan.FromMinutes(15));
        Assert.Equal(1, atFifteen);
        Assert.Equal("Expired", await StatusAsync(reservation.Id));
    }

    private Task<int> ReleaseExpiredAsync(DateTimeOffset now) =>
        Database.WithDbAsync(db => ReservationRelease.ReleaseExpiredAsync(db, now, CancellationToken.None));

    private async Task<string> StatusAsync(Guid id) =>
        (await Client.GetFromJsonAsync<ReservationResponse>($"/reservations/{id}"))!.Status;
}
