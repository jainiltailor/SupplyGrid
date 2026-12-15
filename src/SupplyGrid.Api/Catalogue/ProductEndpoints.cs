using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Database;

namespace SupplyGrid.Api.Catalogue;

public static class ProductEndpoints
{
    public static void MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var products = app.MapGroup("/products").WithTags("Products");

        products.MapGet("/", ListProducts);
        products.MapGet("/{id:guid}", GetProduct);
        products.MapPost("/", CreateProduct);
    }

    private static async Task<Ok<List<ProductResponse>>> ListProducts(
        SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var products = await db.Products
            .AsNoTracking()
            .OrderBy(p => p.Code)
            .Select(p => new ProductResponse(p.Id, p.Code, p.Name, p.Price))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(products);
    }

    private static async Task<Results<Ok<ProductResponse>, NotFound>> GetProduct(
        Guid id, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        return product is null ? TypedResults.NotFound() : TypedResults.Ok(ProductResponse.From(product));
    }

    private static async Task<Results<Created<ProductResponse>, ValidationProblem, ProblemHttpResult>> CreateProduct(
        CreateProductRequest request, SupplyGridDbContext db, CancellationToken cancellationToken)
    {
        var errors = ProductRules.Validate(request);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors, title: "The product is not valid.");
        }

        var code = ProductRules.NormaliseCode(request.Code);

        // Fast path: gives a clear answer in the usual case without trying to save.
        if (await db.Products.AnyAsync(p => p.Code == code, cancellationToken))
        {
            return DuplicateCode(code);
        }

        var product = new Product(code, ProductRules.NormaliseName(request.Name), request.Price!.Value);
        db.Products.Add(product);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Two requests with the same code both passed the check above at the same moment.
            // The unique index let only one of them save, so this one gets the same answer.
            return DuplicateCode(code);
        }

        return TypedResults.Created($"/products/{product.Id}", ProductResponse.From(product));
    }

    private static ProblemHttpResult DuplicateCode(string code) =>
        TypedResults.Problem(
            title: "The product code is already in use.",
            detail: $"A product with code {code} already exists. Product codes must be unique.",
            statusCode: StatusCodes.Status409Conflict);
}
