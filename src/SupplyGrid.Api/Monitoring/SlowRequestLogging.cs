using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Options;

namespace SupplyGrid.Api.Monitoring;

// Writes a warning for every request slower than the limit, so slow requests show up in the logs and on
// the dashboard without anyone having to look at charts. It runs first, so the time includes everything.
public sealed partial class SlowRequestLogging(
    RequestDelegate next, ILogger<SlowRequestLogging> logger, IOptions<MonitoringOptions> options, TimeProvider clock)
{
    private static readonly Counter<long> SlowRequests = TelemetrySetup.Meter.CreateCounter<long>(
        "supplygrid.http.slow_requests", description: "Requests slower than Monitoring:SlowRequestAfter.");

    public async Task InvokeAsync(HttpContext context)
    {
        var started = clock.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var elapsed = clock.GetElapsedTime(started);
            var limit = options.Value.SlowRequestAfter;
            if (elapsed > limit)
            {
                // The route, such as /orders/{id:guid}, groups requests for the same endpoint and keeps ids out of the log.
                var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(no endpoint)";
                SlowRequests.Add(1, new KeyValuePair<string, object?>("http.route", route));
                Activity.Current?.SetTag("supplygrid.slow_request", true);
                LogSlowRequest(
                    logger, context.Request.Method, route, (long)elapsed.TotalMilliseconds, context.Response.StatusCode, (long)limit.TotalMilliseconds);
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Slow request: {Method} {Route} took {ElapsedMs} ms and returned {StatusCode}. The limit is {LimitMs} ms.")]
    private static partial void LogSlowRequest(ILogger logger, string method, string route, long elapsedMs, int statusCode, long limitMs);
}
