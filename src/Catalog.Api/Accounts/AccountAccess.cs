using System.Security.Claims;
using Catalog.Api.Infrastructure;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Catalog.Api.Accounts;

internal static class AccessPolicies
{
    public const string CurrentAccount = "CurrentAccount";
    public const string Admin = "CurrentAdministrator";
}

internal sealed record CurrentAccountRequirement(string? RequiredRole = null) : IAuthorizationRequirement;

internal sealed class CurrentAccountHandler(AccountAccess access) : AuthorizationHandler<CurrentAccountRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        CurrentAccountRequirement requirement)
    {
        var cancellationToken = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        var current = await access.CurrentAsync(context.User, cancellationToken);
        if (current is not null && (requirement.RequiredRole is null || current.Role == requirement.RequiredRole))
        {
            context.Succeed(requirement);
        }
    }
}

internal sealed class AccountAccess(CatalogDbContext db, IOptions<IdentityOptions> identity)
{
    private const string Membership = """
        FROM AspNetUsers users
        INNER JOIN AspNetUserRoles memberships ON memberships.UserId = users.Id
        INNER JOIN AspNetRoles roles ON roles.Id = memberships.RoleId
        """;

    public async Task<AccountResponse?> CurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var claimNames = identity.Value.ClaimsIdentity;
        var ticketStamp = principal.FindFirstValue(claimNames.SecurityStampClaimType);
        var ticketRole = principal.FindFirstValue(claimNames.RoleClaimType);
        if (ticketStamp is null || ticketRole is not (AccountRoles.Admin or AccountRoles.User)
            || !Guid.TryParse(principal.FindFirstValue(claimNames.UserIdClaimType), out var id))
        {
            return null;
        }

        const string sql = "SELECT users.Id, users.Email, roles.Name AS Role, users.SecurityStamp "
            + Membership + " WHERE users.Id = @Id;";
        var current = await db.Database.GetDbConnection().QuerySingleOrDefaultAsync<CurrentAccount>(
            new CommandDefinition(sql, new { Id = id }, db.Database.CurrentTransaction?.GetDbTransaction(),
                cancellationToken: cancellationToken));
        return current is not null && current.SecurityStamp == ticketStamp && current.Role == ticketRole
            ? new AccountResponse(current.Id, current.Email, current.Role)
            : null;
    }

    public async Task<IReadOnlyList<AccountResponse>> DirectoryAsync(CancellationToken cancellationToken)
    {
        const string sql = "SELECT users.Id, users.Email, roles.Name AS Role " + Membership
            + " ORDER BY users.NormalizedEmail, users.Id;";
        return (await db.Database.GetDbConnection().QueryAsync<AccountResponse>(
            new CommandDefinition(sql, cancellationToken: cancellationToken))).AsList();
    }

    private sealed record CurrentAccount(Guid Id, string Email, string Role, string SecurityStamp);
}
