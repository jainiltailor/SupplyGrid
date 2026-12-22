using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SupplyGrid.Api.Orders;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests.Database;

// On Azure the worker runs inside the API, to stay within the free allowance.
public class WorkerInApiTests(SqlServerFixture database) : OrderTestBase(database)
{
    [Fact]
    public async Task The_api_also_processes_order_events_when_asked_to()
    {
        await StockAsync("MUG-001", 10);
        var order = await PlaceOrderAsync((await ReserveAsync("MUG-001", 1)).Id);
        await using var api = Database.Api.WithWebHostBuilder(builder => builder.UseSetting(OrderEventWorker.RunInApiSetting, "true"));
        using var client = api.CreateClient().LogInAs("Manager");

        List<OrderNotificationResponse> notifications = [];
        for (var waited = 0; waited < 60 && notifications.Count == 0; waited++)
        {
            await Task.Delay(250);
            notifications = (await client.GetFromJsonAsync<List<OrderNotificationResponse>>($"/orders/{order.Id}/notifications"))!;
        }

        Assert.Single(notifications);
    }

    [Fact]
    public void The_api_does_not_run_the_worker_by_default()
    {
        Assert.DoesNotContain(Database.Api.Services.GetServices<IHostedService>(), service => service is OrderEventWorker);
    }
}
