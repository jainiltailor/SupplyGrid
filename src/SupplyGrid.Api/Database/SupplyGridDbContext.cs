using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Api.Database;

public class SupplyGridDbContext(DbContextOptions<SupplyGridDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Picks up every IEntityTypeConfiguration in this project, such as ProductConfiguration.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SupplyGridDbContext).Assembly);
    }
}
