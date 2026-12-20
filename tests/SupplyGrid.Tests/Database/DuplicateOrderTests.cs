using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Orders;
using SupplyGrid.Api.Security;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests.Database;

// The website may send the same order twice: a double click, or a retry after a lost response.
// With the same Idempotency-Key, that must still create one order.
public class DuplicateOrderTests(SqlServerFixture database) : OrderTestBase(database)
{
    private static HttpRequestMessage OrderRequest(string key, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/orders") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return request;
    }

    private Task<HttpResponseMessage> SendAsync(string key, Guid reservationId, string reference = "WEB-10042", HttpClient? client = null) =>
        (client ?? Client).SendAsync(OrderRequest(key, new { customerReference = reference, reservationIds = new[] { reservationId } }));

    private Task<int> OrderCountAsync() => Database.WithDbAsync(db => db.Orders.CountAsync());

    [Fact]
    public async Task The_same_request_sent_twice_creates_one_order()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        var key = Guid.NewGuid().ToString();

        var first = await SendAsync(key, reservation.Id);
        var second = await SendAsync(key, reservation.Id);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.False(first.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal("true", second.Headers.GetValues("Idempotency-Replayed").Single());
        var firstOrder = (await first.Content.ReadFromJsonAsync<OrderResponse>())!;
        var secondOrder = (await second.Content.ReadFromJsonAsync<OrderResponse>())!;
        Assert.Equal(firstOrder.Id, secondOrder.Id);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(1, await OrderCountAsync());
        Assert.Equal((10, 3), await StockOfAsync("MUG-001"));
    }

    // A retry still gets the order after it has moved on, as it is now.
    [Fact]
    public async Task A_retry_after_the_order_was_confirmed_returns_it_as_it_is_now()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        var key = Guid.NewGuid().ToString();
        var order = (await (await SendAsync(key, reservation.Id)).Content.ReadFromJsonAsync<OrderResponse>())!;
        await Client.PostAsync($"/orders/{order.Id}/confirm", null);

        var retry = await SendAsync(key, reservation.Id);

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.Equal(("Confirmed", order.Id), ((await retry.Content.ReadFromJsonAsync<OrderResponse>())!.Status, order.Id));
    }

    // A double click: twenty copies arrive at the same moment, before any of them has finished.
    [Fact]
    public async Task Twenty_copies_at_the_same_moment_create_one_order()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);
        var key = Guid.NewGuid().ToString();
        using var gate = new SemaphoreSlim(0);

        var sends = Enumerable.Range(0, 20).Select(async _ =>
        {
            await gate.WaitAsync();
            return await SendAsync(key, reservation.Id);
        }).ToList();
        gate.Release(20);
        var responses = await Task.WhenAll(sends);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var ids = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<OrderResponse>())!.Id));
        Assert.Single(ids.Distinct());
        Assert.Single(responses, r => !r.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(1, await OrderCountAsync());
        Assert.Equal(1, await Database.WithDbAsync(db => db.IdempotencyKeys.CountAsync()));
    }

    [Fact]
    public async Task The_same_key_with_a_different_order_is_refused()
    {
        await StockAsync("MUG-001", 10);
        var first = await ReserveAsync("MUG-001", 3);
        var second = await ReserveAsync("MUG-001", 2);
        var key = Guid.NewGuid().ToString();
        await SendAsync(key, first.Id);

        var reused = await SendAsync(key, second.Id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal(1, await OrderCountAsync());
        Assert.Equal("Active", await ReservationStatusAsync(second.Id));
    }

    // Without a key there is no protection: each request is a new order attempt.
    [Fact]
    public async Task Without_a_key_a_repeat_is_treated_as_a_new_attempt()
    {
        await StockAsync("MUG-001", 10);
        var reservation = await ReserveAsync("MUG-001", 3);

        var first = await PlaceAsync(reservation.Id);
        var second = await PlaceAsync(reservation.Id);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(1, await OrderCountAsync());
    }

    // A failed attempt does not use up the key, so the website can fix the problem and retry with it.
    [Fact]
    public async Task A_failed_request_does_not_use_up_the_key()
    {
        await StockAsync("MUG-001", 10);
        var released = await ReserveAsync("MUG-001", 3);
        await Client.PostAsync($"/reservations/{released.Id}/release", null);
        var key = Guid.NewGuid().ToString();

        var failed = await SendAsync(key, released.Id);
        var fresh = await ReserveAsync("MUG-001", 3);
        var retried = await SendAsync(key, fresh.Id);

        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
    }

    // Keys belong to whoever sent them: two callers who pick the same key do not see each other's orders.
    [Fact]
    public async Task Two_callers_with_the_same_key_get_their_own_orders()
    {
        await StockAsync("MUG-001", 10);
        using var shopA = Database.Api.CreateClient().LogInAs(Roles.Website);
        using var shopB = Database.Api.CreateClient().LogInAs(Roles.Website);
        var reservationA = await ReserveAsync("MUG-001", 3);
        var reservationB = await ReserveAsync("MUG-001", 2);

        var a = await SendAsync("same-key", reservationA.Id, client: shopA);
        var b = await SendAsync("same-key", reservationB.Id, client: shopB);

        Assert.Equal(HttpStatusCode.Created, a.StatusCode);
        Assert.Equal(HttpStatusCode.Created, b.StatusCode);
        Assert.False(b.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(2, await OrderCountAsync());
    }

    // An empty key is refused too, which IdempotencyRulesTests covers: the in-memory test server drops empty
    // headers before the API sees them, so it can only be tried against the real server.
    [Fact]
    public async Task A_malformed_key_is_rejected()
    {
        var response = await SendAsync("has space", Guid.CreateVersion7());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Idempotency-Key", await response.Content.ReadAsStringAsync());
    }
}
