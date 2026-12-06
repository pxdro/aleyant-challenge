using System.Data;
using Catalog.Api.Infrastructure;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Catalog.Api.Catalog;

internal sealed record CatalogResponse(IReadOnlyList<Category> Categories, IReadOnlyList<Product> Products);

internal sealed class CatalogReader(CatalogDbContext db)
{
    public async Task<CatalogResponse> ReadAsync(IReadOnlyCollection<Guid> selected, CancellationToken cancellationToken)
    {
        const string categorySql = "SELECT Id, Name, ParentId FROM Categories ORDER BY Name, Id;";
        const string productSql = """
            SELECT Id, CategoryId, Name, Description, PriceRange, ImageUrl FROM Products ORDER BY Name, Id;
            """;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var connection = db.Database.GetDbConnection();
        var dbTransaction = transaction.GetDbTransaction();
        var categories = (await connection.QueryAsync<Category>(new CommandDefinition(categorySql,
            transaction: dbTransaction, cancellationToken: cancellationToken))).AsList();
        var products = (await connection.QueryAsync<Product>(new CommandDefinition(productSql,
            transaction: dbTransaction, cancellationToken: cancellationToken))).AsList();
        await transaction.CommitAsync(cancellationToken);

        if (selected.Count == 0)
        {
            return new CatalogResponse(categories, products);
        }

        var matches = new CategoryTree(categories).ExpandBranches(selected);
        return new CatalogResponse(categories, products.Where(product => matches.Contains(product.CategoryId)).ToArray());
    }
}
