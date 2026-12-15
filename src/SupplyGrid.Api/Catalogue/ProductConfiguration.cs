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
    }
}
