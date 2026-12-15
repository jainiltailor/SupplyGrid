using Microsoft.EntityFrameworkCore;

namespace SupplyGrid.Api.Database;

public static class DatabaseSetup
{
    public static void AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<SupplyGridDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("Database")));
    }

    // Local development only: Docker Compose turns this on so one command gives a ready database.
    // Deployed environments will apply migrations as a separate, deliberate step.
    public static async Task MigrateDatabaseIfEnabledAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SupplyGridDbContext>();
        await db.Database.MigrateAsync();
    }
}
