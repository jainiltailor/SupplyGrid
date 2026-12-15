using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SupplyGrid.Api.Catalogue;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> product)
    {
        product.ToTable("Products");
        product.HasKey(p => p.Id);

        product.Property(p => p.Code).HasMaxLength(ProductRules.CodeMaxLength).IsRequired();
        product.Property(p => p.Name).HasMaxLength(ProductRules.NameMaxLength).IsRequired();
        product.Property(p => p.Price).HasPrecision(18, 2);

        // The real guarantee: SQL Server refuses a second product with the same code,
        // even if two requests arrive at the same moment.
        product.HasIndex(p => p.Code).IsUnique();
    }
}
