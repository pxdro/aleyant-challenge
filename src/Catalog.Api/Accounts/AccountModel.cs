using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Api.Accounts;

internal sealed class Account : IdentityUser<Guid>;

internal sealed record BootstrapMarker(string Id);
internal sealed record AccountCredentials(string? Email, string? Password);
internal sealed record ChangeRole(string? Role);
internal sealed record AccountResponse(Guid Id, string Email, string Role);
internal sealed record LoginResponse(string TokenType, string AccessToken, long ExpiresIn, string Role);

internal static class AccountRoles
{
    public const string Admin = "Admin";
    public const string User = "User";
    public static readonly Guid AdminId = new("03000000-0000-0000-0000-000000000001");
    private static readonly Guid UserId = new("03000000-0000-0000-0000-000000000002");

    public static void AddSeedRoles(ModelBuilder model) => model.Entity<IdentityRole<Guid>>().HasData(
        new IdentityRole<Guid> { Id = AdminId, Name = Admin, NormalizedName = "ADMIN", ConcurrencyStamp = AdminId.ToString() },
        new IdentityRole<Guid> { Id = UserId, Name = User, NormalizedName = "USER", ConcurrencyStamp = UserId.ToString() });
}
