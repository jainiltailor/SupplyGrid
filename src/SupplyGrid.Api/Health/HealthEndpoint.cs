using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SupplyGrid.Api.Health;

public static class HealthEndpoint
{
    public const string HealthyMessage = "The API is running";
    public const string UnhealthyMessage = "The API has a problem";

    public static void MapHealthEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteResponse });
    }

    private static Task WriteResponse(HttpContext context, HealthReport report)
    {
        var message = report.Status == HealthStatus.Healthy ? HealthyMessage : UnhealthyMessage;

        return context.Response.WriteAsJsonAsync(new HealthResponse(report.Status.ToString(), message));
    }
}

public record HealthResponse(string Status, string Message);
