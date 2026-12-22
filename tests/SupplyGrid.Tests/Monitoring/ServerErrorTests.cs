using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using SupplyGrid.Tests.Security;

namespace SupplyGrid.Tests.Monitoring;

// When something breaks, the caller gets a trace id, and the same id finds the full error in the logs.
public class ServerErrorTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    [Fact]
    public async Task A_server_error_can_be_found_in_the_logs_by_its_trace_id()
    {
        // A database that cannot be reached: nothing listens on port 1. No user name or password needed.
        var logs = new LogCollector();
        using var api = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Database", "Server=tcp:127.0.0.1,1;Database=SupplyGrid;Connect Timeout=2;Encrypt=False");
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
        });
        var client = api.CreateClient().LogInAs("Staff");

        var response = await client.GetAsync("/warehouses");

        // What the caller sees: a 500 with a trace id, and nothing about the cause.
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("Something went wrong on our side.", body.GetProperty("detail").GetString());
        var traceParent = body.GetProperty("traceId").GetString()!;
        Assert.DoesNotContain("SqlException", body.GetRawText());
        Assert.DoesNotContain("127.0.0.1", body.GetRawText());

        // What the logs hold: the full error, in the same trace. "00-<trace id>-<span id>-01" carries the trace id.
        var traceId = traceParent.Split('-')[1];
        var errors = logs.Entries.Where(e => e.Level == LogLevel.Error).ToList();
        Assert.NotEmpty(errors);
        Assert.All(errors, e => Assert.Equal(traceId, e.TraceId));
        var unhandled = Assert.Single(errors, e => e.Category == "Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware");
        Assert.Contains("Microsoft.Data.SqlClient.SqlException", unhandled.Exception!.ToString());
    }
}
