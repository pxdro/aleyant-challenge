using System.Security.Cryptography;
using System.Text.Json;
using Catalog.Api.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Catalog;

internal sealed class CatalogCommands(CatalogDbContext db, IHubContext<CatalogHub> hub,
    ILogger<CatalogCommands> logger)
{
    public Task<IResult> CreateCategoryAsync(CreateCategory command, CancellationToken cancellationToken)
    {
        var requestId = CatalogFields.Id(command.RequestId, "requestId");
        var name = CatalogFields.CategoryName(command.Name);
        var parent = CatalogFields.Parent(command.ParentId);
        return WriteAsync(async () =>
        {
            if (await ReplayAsync(ResourceKind.Category, requestId, new { name, parent }, cancellationToken))
            {
                return Results.NoContent();
            }

            (await LoadTreeAsync(cancellationToken)).ValidatePlacement(subject: null, parent);
            var category = new Category(Guid.NewGuid(), name, parent);
            db.Categories.Add(category);
            return Results.Created($"/api/categories/{category.Id}", category);
        }, cancellationToken);
    }

    public Task<IResult> RenameCategoryAsync(Guid id, RenameCategory command, CancellationToken cancellationToken)
    {
        var name = CatalogFields.CategoryName(command.Name);
        return WriteAsync(async () =>
        {
            (await CategoryAsync(id, cancellationToken)).Name = name;
            return Results.NoContent();
        }, cancellationToken);
    }

    public Task<IResult> MoveCategoryAsync(Guid id, MoveCategory command, CancellationToken cancellationToken)
    {
        var parent = CatalogFields.Parent(command.ParentId);
        return WriteAsync(async () =>
        {
            var category = await CategoryAsync(id, cancellationToken);
            (await LoadTreeAsync(cancellationToken)).ValidatePlacement(id, parent);
            category.ParentId = parent;
            return Results.NoContent();
        }, cancellationToken);
    }

    public Task<IResult> DeleteCategoryAsync(Guid id, CancellationToken cancellationToken)
    {
        CatalogFields.Id(id, "id");
        return WriteAsync(async () =>
        {
            var category = await db.Categories.FindAsync([id], cancellationToken);
            if (category is null)
            {
                return Results.NoContent();
            }

            if (await db.Categories.AnyAsync(row => row.ParentId == id, cancellationToken)
                || await db.Products.AnyAsync(row => row.CategoryId == id, cancellationToken))
            {
                throw ApiProblem.Conflict("category_not_empty", "Move or remove the category's children and products first.");
            }

            db.Categories.Remove(category);
            return Results.NoContent();
        }, cancellationToken);
    }

    public Task<IResult> CreateProductAsync(CreateProduct command, CancellationToken cancellationToken)
    {
        var requestId = CatalogFields.Id(command.RequestId, "requestId");
        var categoryId = CatalogFields.Id(command.CategoryId, "categoryId");
        var fields = CatalogFields.Product(command.Name, command.Description, command.PriceRange, command.ImageUrl);
        return WriteAsync(async () =>
        {
            if (await ReplayAsync(ResourceKind.Product, requestId, new { categoryId, fields }, cancellationToken))
            {
                return Results.NoContent();
            }

            await RequireDestinationAsync(categoryId, cancellationToken);
            var product = new Product(Guid.NewGuid(), categoryId, fields.Name, fields.Description, fields.PriceRange, fields.ImageUrl);
            db.Products.Add(product);
            return Results.Created($"/api/products/{product.Id}", product);
        }, cancellationToken);
    }

    public Task<IResult> EditProductAsync(Guid id, EditProduct command, CancellationToken cancellationToken)
    {
        var fields = CatalogFields.Product(command.Name, command.Description, command.PriceRange, command.ImageUrl);
        return WriteAsync(async () =>
        {
            (await ProductAsync(id, cancellationToken)).Update(fields);
            return Results.NoContent();
        }, cancellationToken);
    }

    public Task<IResult> MoveProductAsync(Guid id, MoveProduct command, CancellationToken cancellationToken)
    {
        var destination = CatalogFields.Id(command.CategoryId, "categoryId");
        return WriteAsync(async () =>
        {
            var product = await ProductAsync(id, cancellationToken);
            await RequireDestinationAsync(destination, cancellationToken);
            product.CategoryId = destination;
            return Results.NoContent();
        }, cancellationToken);
    }

    public Task<IResult> DeleteProductAsync(Guid id, CancellationToken cancellationToken)
    {
        CatalogFields.Id(id, "id");
        return WriteAsync(async () =>
        {
            var product = await db.Products.FindAsync([id], cancellationToken);
            if (product is not null)
            {
                db.Products.Remove(product);
            }

            return Results.NoContent();
        }, cancellationToken);
    }

    private async Task<IResult> WriteAsync(Func<Task<IResult>> command, CancellationToken cancellationToken)
    {
        IResult response;
        int affected;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await SqlLocks.CatalogAsync(db, cancellationToken);
            response = await command();

            try
            {
                affected = await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (SqlErrors.Contains(exception, 2601, 2627)
                && exception.Entries.Any(entry => entry.Entity is Category))
            {
                throw ApiProblem.Conflict("duplicate_category_name", "A category with this name already exists.");
            }

            await transaction.CommitAsync(CancellationToken.None);
        }

        if (affected > 0)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await hub.Clients.All.SendAsync("CatalogChanged", deadline.Token);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Could not publish CatalogChanged after committing a catalog write.");
            }
        }

        return response;
    }

    private async Task<bool> ReplayAsync(ResourceKind kind, Guid requestId, object normalized, CancellationToken cancellationToken)
    {
        var fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized));
        var existing = await db.CreationReceipts.FindAsync([kind, requestId], cancellationToken);
        if (existing is null)
        {
            db.CreationReceipts.Add(new CreationReceipt(kind, requestId, fingerprint));
            return false;
        }

        if (!existing.Fingerprint.AsSpan().SequenceEqual(fingerprint))
        {
            throw ApiProblem.Conflict("create_id_conflict", "requestId was already used for another creation request.");
        }

        return true;
    }

    private async Task<CategoryTree> LoadTreeAsync(CancellationToken cancellationToken) =>
        new(await db.Categories.AsNoTracking().ToListAsync(cancellationToken));

    private async Task<Category> CategoryAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Categories.FindAsync([CatalogFields.Id(id, "id")], cancellationToken)
            ?? throw ApiProblem.Missing("The category does not exist.");

    private async Task RequireDestinationAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.Categories.AnyAsync(row => row.Id == id, cancellationToken))
        {
            throw ApiProblem.Missing("The destination category does not exist.");
        }
    }

    private async Task<Product> ProductAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Products.FindAsync([CatalogFields.Id(id, "id")], cancellationToken)
            ?? throw ApiProblem.Missing("The product does not exist.");
}
