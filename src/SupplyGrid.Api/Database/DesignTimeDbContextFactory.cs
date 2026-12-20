using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SupplyGrid.Api.Database;

// Used only by "dotnet ef" when adding a migration. It builds the database context directly instead of
// starting the whole API, which needs login settings that have nothing to do with migrations. Adding a
// migration never connects to a database, so the connection string holds no server or password.
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<SupplyGridDbContext>
{
    public SupplyGridDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SupplyGridDbContext>().UseSqlServer("Server=(design-time-only)").Options);
}
