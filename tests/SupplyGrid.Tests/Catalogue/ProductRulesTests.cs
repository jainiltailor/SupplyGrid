using SupplyGrid.Api.Catalogue;

namespace SupplyGrid.Tests.Catalogue;

public class ProductRulesTests
{
    private static CreateProductRequest Valid() => new("MUG-001", "Stoneware mug", 12.50m);

    [Fact]
    public void A_valid_product_has_no_errors()
    {
        Assert.Empty(ProductRules.Validate(Valid()));
    }

    [Theory]
    [InlineData(null, "Code is required.")]
    [InlineData("   ", "Code is required.")]
    [InlineData("AB", "Code must be 3 to 20 characters.")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU", "Code must be 3 to 20 characters.")]
    [InlineData("MUG 001", "Code can only contain letters, numbers and single hyphens between them, for example MUG-001.")]
    [InlineData("MUG--001", "Code can only contain letters, numbers and single hyphens between them, for example MUG-001.")]
    [InlineData("-MUG", "Code can only contain letters, numbers and single hyphens between them, for example MUG-001.")]
    public void An_invalid_code_is_rejected(string? code, string expected)
    {
        var errors = ProductRules.Validate(Valid() with { Code = code });

        Assert.Equal([expected], errors["code"]);
    }

    [Theory]
    [InlineData(null, "Name is required.")]
    [InlineData("  ", "Name is required.")]
    public void A_missing_name_is_rejected(string? name, string expected)
    {
        var errors = ProductRules.Validate(Valid() with { Name = name });

        Assert.Equal([expected], errors["name"]);
    }

    [Fact]
    public void A_name_over_100_characters_is_rejected()
    {
        var errors = ProductRules.Validate(Valid() with { Name = new string('a', 101) });

        Assert.Equal(["Name must be 100 characters or fewer."], errors["name"]);
    }

    [Theory]
    [InlineData(null, "Price is required.")]
    [InlineData("0", "Price must be more than 0.")]
    [InlineData("-1", "Price must be more than 0.")]
    [InlineData("100000.01", "Price must be 100,000 or less.")]
    [InlineData("9.999", "Price can have at most 2 decimal places.")]
    public void An_invalid_price_is_rejected(string? price, string expected)
    {
        var errors = ProductRules.Validate(Valid() with { Price = price is null ? null : decimal.Parse(price) });

        Assert.Equal([expected], errors["price"]);
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var errors = ProductRules.Validate(new CreateProductRequest(null, null, null));

        Assert.Equal(["code", "name", "price"], errors.Keys.Order());
    }

    [Theory]
    [InlineData(" mug-001 ", "MUG-001")]
    [InlineData("Mug-001", "MUG-001")]
    [InlineData(null, "")]
    public void Codes_are_trimmed_and_upper_cased(string? code, string expected)
    {
        Assert.Equal(expected, ProductRules.NormaliseCode(code));
    }
}
