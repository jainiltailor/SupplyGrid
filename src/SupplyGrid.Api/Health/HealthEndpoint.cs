using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SupplyGrid.Api.Health;

public static class HealthEndpoint
{
    public const string HealthyMessage = "API and the database are working";
    public const string UnhealthyMessage = "API can't reach the database";

    public static void MapHealthEndpoint(this IEndpointRouteBuilder app)
    {
        // Public, so monitoring tools can check the API without logging in. It shows no stock or customer data.
        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteResponse }).AllowAnonymous();
    }

    private static Task WriteResponse(HttpContext context, HealthReport report)
    {
        var message = report.Status == HealthStatus.Healthy ? HealthyMessage : UnhealthyMessage;

        return context.Response.WriteAsJsonAsync(new HealthResponse(report.Status.ToString(), message));
    }
}

public record HealthResponse(string Status, string Message);
