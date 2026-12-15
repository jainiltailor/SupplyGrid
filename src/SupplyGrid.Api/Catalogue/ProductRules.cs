using System.Globalization;
using System.Text.RegularExpressions;

namespace SupplyGrid.Api.Catalogue;

public static partial class ProductRules
{
    public const int CodeMinLength = 3;
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;
    public const decimal MaxPrice = 100_000m;

    // "mug-001 " and "MUG-001" are the same product code.
    public static string NormaliseCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    public static string NormaliseName(string? name) => (name ?? string.Empty).Trim();

    // Returns every problem at once, keyed by field name, so the caller can fix them all in one go.
    public static Dictionary<string, string[]> Validate(CreateProductRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        var code = NormaliseCode(request.Code);
        if (code.Length == 0)
        {
            errors["code"] = ["Code is required."];
        }
        else if (code.Length is < CodeMinLength or > CodeMaxLength)
        {
            errors["code"] = [$"Code must be {CodeMinLength} to {CodeMaxLength} characters."];
        }
        else if (!CodePattern().IsMatch(code))
        {
            errors["code"] = ["Code can only contain letters, numbers and single hyphens between them, for example MUG-001."];
        }

        var name = NormaliseName(request.Name);
        if (name.Length == 0)
        {
            errors["name"] = ["Name is required."];
        }
        else if (name.Length > NameMaxLength)
        {
            errors["name"] = [$"Name must be {NameMaxLength} characters or fewer."];
        }

        if (request.Price is not { } price)
        {
            errors["price"] = ["Price is required."];
        }
        else if (price <= 0)
        {
            errors["price"] = ["Price must be more than 0."];
        }
        else if (price > MaxPrice)
        {
            errors["price"] = [$"Price must be {MaxPrice.ToString("N0", CultureInfo.InvariantCulture)} or less."];
        }
        else if (decimal.Round(price, 2) != price)
        {
            errors["price"] = ["Price can have at most 2 decimal places."];
        }

        return errors;
    }

    [GeneratedRegex("^[A-Z0-9]+(-[A-Z0-9]+)*$")]
    private static partial Regex CodePattern();
}
