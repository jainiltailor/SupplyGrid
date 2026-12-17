using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Health;
using SupplyGrid.Api.Inventory;

var builder = WebApplication.CreateBuilder(args);

// Errors such as 400, 404 and 500 are returned as standard "problem details" JSON.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    if (context.Exception is BadHttpRequestException)
    {
        context.ProblemDetails.Detail =
            "The request body could not be read. Check that it is valid JSON and that each field has the right type, for example a number for price.";
    }
});
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// A request the API cannot read, such as "price": "cheap", is the caller's mistake (400), not a server error (500).
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

await app.MigrateDatabaseIfEnabledAsync();

app.MapHealthEndpoint();
app.MapProductEndpoints();
app.MapStockEndpoints();

app.Run();
