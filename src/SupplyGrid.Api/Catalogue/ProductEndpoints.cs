using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SupplyGrid.Api.Audit;
using SupplyGrid.Api.Database;
using SupplyGrid.Api.Security;

namespace SupplyGrid.Api.Catalogue;

public static class ProductEndpoints
{
    public static void MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var products = app.MapGroup("/products").WithTags("Products");

        products.MapGet("/", ListProducts)
            .WithSummary("List all products")
            .WithDescription("Returns every product, sorted by code. No login needed.")
            .AllowAnonymous();
        products.MapGet("/{id:guid}", GetProduct)
            .WithSummary("Get one product")
            .WithDescription("Returns 404 if no product has this id. No login needed.")
            .AllowAnonymous();
        products.MapPost("/", CreateProduct)
            .WithSummary("Create a product")
            .WithDescription("Code: 3 to 20 letters, numbers and single hyphens, stored upper case. Name: up to 100 characters. Price: more than 0, at most 100,000, with up to 2 decimal places. Returns 400 listing every problem, or 409 if the code is already in use. Role: Manager.")
            .RequireAuthorization(Policies.CanManageCatalogue);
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
        CreateProductRequest request, ClaimsPrincipal user, SupplyGridDbContext db, TimeProvider clock, CancellationToken cancellationToken)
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
        db.AuditEntries.Add(new AuditEntry(
            AuditAction.ProductCreated,
            Actor.From(user),
            clock.GetUtcNow(),
            FormattableString.Invariant($"{product.Code}, {product.Name}, price {product.Price:0.00}"))
        {
            ProductId = product.Id,
        });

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
