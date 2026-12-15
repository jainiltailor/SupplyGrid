namespace SupplyGrid.Api.Catalogue;

// Every field is nullable so a missing value reaches ProductRules and gets a clear message,
// instead of failing while the JSON is read.
public record CreateProductRequest(string? Code, string? Name, decimal? Price);

public record ProductResponse(Guid Id, string Code, string Name, decimal Price)
{
    public static ProductResponse From(Product product) =>
        new(product.Id, product.Code, product.Name, product.Price);
}
