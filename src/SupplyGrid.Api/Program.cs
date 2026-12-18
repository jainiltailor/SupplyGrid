using SupplyGrid.Api.Catalogue;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Health;
using SupplyGrid.Api.Inventory;
using SupplyGrid.Api.Security;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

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

// The clock, injected so tests can control the time (reservation expiry in task 8 depends on it).
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<ReservationOptions>()
    .Bind(builder.Configuration.GetSection(ReservationOptions.Section))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<ReservationOptions>, ReservationOptionsValidator>();
builder.Services.AddHostedService<ReservationExpiryService>();
builder.Services.AddLogin(builder.Configuration, builder.Environment);
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerLoginDocumentTransformer>());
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

app.Run();
