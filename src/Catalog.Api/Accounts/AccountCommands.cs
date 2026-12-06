using System.Net.Mail;
using System.Security.Claims;
using Catalog.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Catalog.Api.Accounts;

internal sealed class AccountCommands(CatalogDbContext db, UserManager<Account> users, SignInManager<Account> signIn,
    AccountAccess access, IOptionsMonitor<BearerTokenOptions> bearerOptions, IOptions<IdentityOptions> identity)
{
    private const string BootstrapId = "bob-account";
    private const string BobEmail = "bob@email.com";
    private const int PasswordLimit = 128;

    public async Task<IResult> RegisterAsync(AccountCredentials credentials, CancellationToken cancellationToken)
    {
        var email = GetEmail(credentials.Email);
        var password = GetPassword(credentials.Password);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SqlLocks.AccountsAsync(db, cancellationToken);
        var account = await CreateAsync(email, password, AccountRoles.User);
        await transaction.CommitAsync(cancellationToken);
        return Results.Json(new AccountResponse(account.Id, email, AccountRoles.User), statusCode: 201);
    }

    public async Task<LoginResponse> LoginAsync(AccountCredentials credentials)
    {
        var email = GetEmail(credentials.Email);
        var password = GetPassword(credentials.Password);
        var account = await users.FindByEmailAsync(email);

        if (account is null || !(await signIn.CheckPasswordSignInAsync(account, password, lockoutOnFailure: true)).Succeeded)
        {
            throw new ApiProblem(401, "invalid_credentials", "Email or password is incorrect.");
        }

        var principal = await signIn.CreateUserPrincipalAsync(account);
        var role = principal.FindFirstValue(identity.Value.ClaimsIdentity.RoleClaimType);
        if (role is not (AccountRoles.Admin or AccountRoles.User))
        {
            throw new ApiProblem(401, "invalid_credentials", "Email or password is incorrect.");
        }

        const string scheme = BearerTokenDefaults.AuthenticationScheme;
        var options = bearerOptions.Get(scheme);
        var now = (options.TimeProvider ?? TimeProvider.System).GetUtcNow();
        var properties = new AuthenticationProperties { ExpiresUtc = now + options.BearerTokenExpiration };
        var ticket = new AuthenticationTicket(principal, properties, scheme);
        var token = options.BearerTokenProtector.Protect(ticket);
        return new LoginResponse("Bearer", token, (long)options.BearerTokenExpiration.TotalSeconds, role);
    }

    public Task<IResult> ChangeRoleAsync(Guid id, ChangeRole body, ClaimsPrincipal actor, CancellationToken cancellationToken)
    {
        if (body.Role is not (AccountRoles.Admin or AccountRoles.User))
        {
            throw ApiProblem.Invalid("role must be User or Admin.");
        }

        var desiredRole = body.Role;
        return AdminWriteAsync(id, actor, async (target, currentRole) =>
        {
            if (desiredRole == currentRole)
            {
                return;
            }

            await RequireAnotherAdminAsync(currentRole, cancellationToken);
            EnsureSuccess(await users.RemoveFromRoleAsync(target, currentRole));
            EnsureSuccess(await users.AddToRoleAsync(target, desiredRole));
            EnsureSuccess(await users.UpdateSecurityStampAsync(target));
        }, cancellationToken);
    }

    public Task<IResult> DeleteAsync(Guid id, ClaimsPrincipal actor, CancellationToken cancellationToken) =>
        AdminWriteAsync(id, actor, async (target, currentRole) =>
        {
            await RequireAnotherAdminAsync(currentRole, cancellationToken);
            EnsureSuccess(await users.DeleteAsync(target));
        }, cancellationToken);

    public async Task BootstrapBobAsync(string? password)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await SqlLocks.AccountsAsync(db, CancellationToken.None);
        if (!await db.BootstrapMarkers.AnyAsync(marker => marker.Id == BootstrapId))
        {
            if (string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException("BOB_PASSWORD is required for the first configured local bootstrap.");
            }

            if (await users.FindByEmailAsync(BobEmail) is null)
            {
                await CreateAsync(BobEmail, GetPassword(password), AccountRoles.Admin);
            }

            db.BootstrapMarkers.Add(new BootstrapMarker(BootstrapId));
            await db.SaveChangesAsync();
        }

        await transaction.CommitAsync();
    }

    private async Task<IResult> AdminWriteAsync(Guid id, ClaimsPrincipal actor, Func<Account, string, Task> action,
        CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            throw ApiProblem.Invalid("id must be a non-empty UUID.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SqlLocks.AccountsAsync(db, cancellationToken);
        if ((await access.CurrentAsync(actor, cancellationToken))?.Role != AccountRoles.Admin)
        {
            return Results.Forbid();
        }

        var target = await users.FindByIdAsync(id.ToString()) ?? throw ApiProblem.Missing("The account does not exist.");
        var currentRole = (await users.GetRolesAsync(target)).Single();
        await action(target, currentRole);
        await transaction.CommitAsync(CancellationToken.None);
        return Results.NoContent();
    }

    private async Task RequireAnotherAdminAsync(string currentRole, CancellationToken cancellationToken)
    {
        if (currentRole == AccountRoles.Admin
            && await db.UserRoles.CountAsync(row => row.RoleId == AccountRoles.AdminId, cancellationToken) <= 1)
        {
            throw ApiProblem.Conflict("last_admin", "The catalog must keep at least one administrator.");
        }
    }

    private async Task<Account> CreateAsync(string email, string password, string role)
    {
        var account = new Account { Id = Guid.NewGuid(), Email = email, UserName = email };
        try
        {
            EnsureSuccess(await users.CreateAsync(account, password));
        }
        catch (DbUpdateException exception) when (SqlErrors.Contains(exception, 2601, 2627))
        {
            throw DuplicateEmail();
        }

        EnsureSuccess(await users.AddToRoleAsync(account, role));
        return account;
    }

    private static string GetEmail(string? value)
    {
        var email = value?.Trim();
        return email is { Length: > 0 and <= 256 } && MailAddress.TryCreate(email, out var address)
            && string.Equals(email, address.Address, StringComparison.Ordinal)
            ? email
            : throw ApiProblem.Invalid("Enter a valid email address up to 256 characters.");
    }

    private static string GetPassword(string? password) => password is { Length: > 0 and <= PasswordLimit }
        ? password
        : throw ApiProblem.Invalid($"Password must have between 1 and {PasswordLimit} characters.");

    private static ApiProblem DuplicateEmail() =>
        ApiProblem.Conflict("duplicate_email", "An account with this email already exists.");

    private static void EnsureSuccess(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = result.Errors.ToArray();
        if (errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
        {
            throw DuplicateEmail();
        }

        if (errors.Any(error => error.Code == "ConcurrencyFailure"))
        {
            throw ApiProblem.Conflict("account_changed", "The account changed. Refresh and try again.");
        }

        throw ApiProblem.Invalid(string.Join(" ", errors.Select(error => error.Description)));
    }
}
