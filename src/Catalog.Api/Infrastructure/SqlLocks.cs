using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Catalog.Api.Infrastructure;

internal static class SqlLocks
{
    public static Task CatalogAsync(CatalogDbContext db, CancellationToken cancellationToken) =>
        AcquireAsync(db, "CatalogWrites", ApiProblem.CatalogBusy, cancellationToken);

    public static Task AccountsAsync(CatalogDbContext db, CancellationToken cancellationToken) =>
        AcquireAsync(db, "AccountWrites", ApiProblem.AccountsBusy, cancellationToken);

    private static async Task AcquireAsync(CatalogDbContext db, string resource, Func<ApiProblem> onBusy,
        CancellationToken cancellationToken)
    {
        const string sql = """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 5000;
            SELECT @result;
            """;
        var command = new CommandDefinition(sql, new { Resource = resource },
            db.Database.CurrentTransaction!.GetDbTransaction(), cancellationToken: cancellationToken);
        var result = await db.Database.GetDbConnection().ExecuteScalarAsync<int>(command);
        if (result is -1 or -2 or -3)
        {
            throw onBusy();
        }

        if (result < 0)
        {
            throw new InvalidOperationException($"Application lock {resource} failed with result {result}.");
        }
    }
}
