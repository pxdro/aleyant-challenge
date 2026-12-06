using Catalog.Api.Accounts;
using Catalog.Api.Infrastructure;

namespace Catalog.Api.Catalog;

internal static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this WebApplication app)
    {
        app.MapGet("/api/catalog", ReadAsync).AllowAnonymous();

        var categories = app.MapGroup("/api/categories").RequireAuthorization(AccessPolicies.Admin);
        categories.MapPost("", (CreateCategory body, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.CreateCategoryAsync(body, cancellationToken));
        categories.MapPut("/{id}/name", (Guid id, RenameCategory body, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.RenameCategoryAsync(id, body, cancellationToken));
        categories.MapPut("/{id}/parent", (Guid id, MoveCategory body, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.MoveCategoryAsync(id, body, cancellationToken));
        categories.MapDelete("/{id}", (Guid id, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.DeleteCategoryAsync(id, cancellationToken));

        var products = app.MapGroup("/api/products").RequireAuthorization(AccessPolicies.Admin);
        products.MapPost("", (CreateProduct body, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.CreateProductAsync(body, cancellationToken));
        products.MapPut("/{id}/details", (Guid id, EditProduct body, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.EditProductAsync(id, body, cancellationToken));
        products.MapPut("/{id}/category", (Guid id, MoveProduct body, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.MoveProductAsync(id, body, cancellationToken));
        products.MapDelete("/{id}", (Guid id, CatalogCommands commands, CancellationToken cancellationToken) =>
            commands.DeleteProductAsync(id, cancellationToken));
    }

    private static Task<CatalogResponse> ReadAsync(HttpContext context, CatalogReader reader, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var ids = new HashSet<Guid>();
        foreach (var value in context.Request.Query["categoryId"])
        {
            if (!Guid.TryParseExact(value, "D", out var id) || id == Guid.Empty)
            {
                throw ApiProblem.Invalid("Each categoryId must be a non-empty UUID.");
            }

            ids.Add(id);
        }

        return reader.ReadAsync(ids, cancellationToken);
    }
}
