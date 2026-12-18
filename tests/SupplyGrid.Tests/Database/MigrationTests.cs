using Microsoft.EntityFrameworkCore;

namespace SupplyGrid.Tests.Database;

public class MigrationTests(SqlServerFixture database) : DatabaseTestBase(database)
{
    [Fact]
    public async Task Every_migration_has_been_applied()
    {
        var pending = await Database.WithDbAsync(db => db.Database.GetPendingMigrationsAsync());

        Assert.Empty(pending);
    }

    // Fails if someone changes an entity or its configuration but forgets to add a migration.
    [Fact]
    public async Task The_model_has_no_changes_missing_a_migration()
    {
        var hasChanges = await Database.WithDbAsync(db => Task.FromResult(db.Database.HasPendingModelChanges()));

        Assert.False(hasChanges);
    }

    [Fact]
    public async Task The_three_warehouses_exist()
    {
        var codes = await Database.WithDbAsync(db => db.Warehouses.OrderBy(w => w.Code).Select(w => w.Code).ToListAsync());

        Assert.Equal(["MID", "NTH", "STH"], codes);
    }
}
