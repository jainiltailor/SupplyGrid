using SupplyGrid.Api.Audit;
using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Health;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Monitoring;
using SupplyGrid.Api.Orders;
using SupplyGrid.Api.Security;
using Scalar.AspNetCore;

// The same app runs as the API or, in its own container, as the background worker.
if (args.Contains(OrderEventWorker.Switch))
{
    await OrderEventWorker.RunAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry("supplygrid-api");

// Errors such as 400, 404 and 500 are returned as standard "problem details" JSON.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    // A server error tells the caller nothing about the cause, but gives the trace id to find it in the logs.
    if (context.ProblemDetails.Status == StatusCodes.Status500InternalServerError)
    {
        context.ProblemDetails.Detail =
            "Something went wrong on our side. If you report it, include the traceId below so it can be found in the logs.";
    }

    if (context.Exception is BadHttpRequestException)
    {
        context.ProblemDetails.Detail =
            "The request body could not be read. Check that it is valid JSON and that each field has the right type, for example a number for price.";
    }
});
builder.Services.AddDatabase(builder.Configuration);

// The clock, injected so tests can control the time (reservation expiry in task 8 depends on it).
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddReservations(builder.Configuration);
builder.Services.AddMonitoring(builder.Configuration);
if (builder.Configuration.GetValue<bool>(OrderEventWorker.RunInApiSetting))
{
    builder.Services.AddOrderEventWorker();
}
builder.Services.AddLogin(builder.Configuration, builder.Environment);
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerLoginDocumentTransformer>());
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// First, so the time it measures includes everything else, errors too.
app.UseMiddleware<SlowRequestLogging>();

// A request the API cannot read, such as "price": "cheap", is the caller's mistake (400), not a server error (500).
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

// Reads the login token, then checks the caller may use the endpoint: 401 without a valid token,
// 403 with a valid token but the wrong role.
app.UseAuthentication();
app.UseAuthorization();

await app.MigrateDatabaseIfEnabledAsync();

// API docs: the OpenAPI description at /openapi/v1.json and a page to try the endpoints at /scalar.
// Local development only for now, so the docs are not public until the app is deployed on purpose.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.MapHealthEndpoint();
app.MapProductEndpoints();
app.MapStockEndpoints();
app.MapReservationEndpoints();
app.MapOrderEndpoints();
app.MapAuditEndpoints();

app.Run();
