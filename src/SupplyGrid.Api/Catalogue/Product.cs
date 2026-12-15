namespace SupplyGrid.Api.Catalogue;

public class Product
{
    // Used by Entity Framework when it reads a product from the database.
    private Product()
    {
    }

    public Product(string code, string name, decimal price)
    {
        Id = Guid.CreateVersion7();
        Code = code;
        Name = name;
        Price = price;
    }

    public Guid Id { get; private set; }

    // Stored upper case, for example "MUG-001". See ProductRules.NormaliseCode.
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public decimal Price { get; private set; }
}
