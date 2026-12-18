using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Inventory;

namespace SupplyGrid.Tests.Database;

// The project's main promise: 0 oversold items when 500 customers try to reserve 100 units at the same moment.
// Every request goes through the whole API to a real SQL Server, all at once, as it would on a busy sale day.
public class OversellingTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    private const int UnitsInStock = 100;
    private const int Customers = 500;

    [Fact]
    public async Task Five_hundred_customers_for_one_hundred_units_reserve_exactly_one_hundred()
    {
        await StockAsync("MUG-001", UnitsInStock);

        var responses = await ReserveAllAtOnceAsync(Enumerable.Repeat(1, Customers));

        // Compared as one result, so a failure shows every number at once.
        var outcome = await OutcomeAsync(responses);
        Assert.Equal(
            new Outcome(Reserved: 100, Refused: 400, Errors: 0, ReservedInStock: 100, ReservationRows: 100, Available: 0),
            outcome);
    }

    // Customers ask for different amounts, so the last units are fought over by requests of every size.
    [Fact]
    public async Task Customers_asking_for_different_amounts_never_reserve_more_than_the_stock()
    {
        await StockAsync("MUG-001", UnitsInStock);
        var amounts = Enumerable.Range(0, Customers).Select(i => (i % 5) + 1).ToList();

        var responses = await ReserveAllAtOnceAsync(amounts);

        var outcome = await OutcomeAsync(responses);
        var unitsGranted = responses.Zip(amounts).Where(r => r.First.StatusCode == HttpStatusCode.Created).Sum(r => r.Second);
        Assert.Equal(0, outcome.Errors);
        Assert.Equal(Customers, outcome.Reserved + outcome.Refused);
        Assert.InRange(unitsGranted, 1, UnitsInStock);
        Assert.Equal(unitsGranted, outcome.ReservedInStock);
        Assert.Equal(outcome.Reserved, outcome.ReservationRows);
        Assert.Equal(UnitsInStock - unitsGranted, outcome.Available);
    }

    private record Outcome(int Reserved, int Refused, int Errors, int ReservedInStock, int ReservationRows, int Available);

    private async Task StockAsync(string productCode, int quantity)
    {
        await CreateProductAsync(productCode);
        (await Client.PostAsJsonAsync("/warehouses/NTH/stock", new { productCode, quantity })).EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage[]> ReserveAllAtOnceAsync(IEnumerable<int> amounts)
    {
        // Every request is created first and released together, so they really arrive at the same moment.
        using var start = new SemaphoreSlim(0);
        var requests = amounts.Select(async quantity =>
        {
            await start.WaitAsync();
            return await Client.PostAsJsonAsync("/reservations", new { warehouseCode = "NTH", productCode = "MUG-001", quantity });
        }).ToList();

        start.Release(requests.Count);
        return await Task.WhenAll(requests);
    }

    private async Task<Outcome> OutcomeAsync(HttpResponseMessage[] responses)
    {
        var level = await Database.WithDbAsync(db => db.StockLevels.AsNoTracking().SingleAsync());
        var rows = await Database.WithDbAsync(db => db.Reservations.CountAsync(r => r.Status == ReservationStatus.Active));

        return new Outcome(
            Reserved: responses.Count(r => r.StatusCode == HttpStatusCode.Created),
            Refused: responses.Count(r => r.StatusCode == HttpStatusCode.Conflict),
            Errors: responses.Count(r => r.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.Conflict)),
            ReservedInStock: level.Reserved,
            ReservationRows: rows,
            Available: level.Quantity - level.Reserved);
    }
}
