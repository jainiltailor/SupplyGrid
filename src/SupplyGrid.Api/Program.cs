using SupplyGrid.Api.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthEndpoint();

app.Run();
