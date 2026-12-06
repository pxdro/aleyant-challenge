namespace Catalog.Api.Accounts;

internal static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        var authentication = app.MapGroup("/api/auth").AddEndpointFilter(NoStoreAsync);
        authentication.MapPost("/register", (AccountCredentials body, AccountCommands commands, CancellationToken cancellationToken) =>
            commands.RegisterAsync(body, cancellationToken)).AllowAnonymous();
        authentication.MapPost("/login", (AccountCredentials body, AccountCommands commands) =>
            commands.LoginAsync(body)).AllowAnonymous();
        authentication.MapGet("/me", async (HttpContext context, AccountAccess access, CancellationToken cancellationToken) =>
            await access.CurrentAsync(context.User, cancellationToken) is { } current
                ? Results.Ok(current)
                : Results.Forbid()).RequireAuthorization(AccessPolicies.CurrentAccount);

        var directory = app.MapGroup("/api/admin/users").RequireAuthorization(AccessPolicies.Admin)
            .AddEndpointFilter(NoStoreAsync);
        directory.MapGet("", (AccountAccess access, CancellationToken cancellationToken) =>
            access.DirectoryAsync(cancellationToken));
        directory.MapPut("/{id}/role", (Guid id, ChangeRole body, HttpContext context, AccountCommands commands, CancellationToken cancellationToken) =>
            commands.ChangeRoleAsync(id, body, context.User, cancellationToken));
        directory.MapDelete("/{id}", (Guid id, HttpContext context, AccountCommands commands, CancellationToken cancellationToken) =>
            commands.DeleteAsync(id, context.User, cancellationToken));
    }

    private static ValueTask<object?> NoStoreAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(context);
    }
}
