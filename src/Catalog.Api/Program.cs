using System.Text.Json.Serialization;
using Catalog.Api.Accounts;
using Catalog.Api.Catalog;
using Catalog.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<CatalogDbContext>((services, options) =>
{
    var connection = services.GetRequiredService<IConfiguration>().GetConnectionString("Catalog")
        ?? throw new InvalidOperationException("ConnectionStrings:Catalog is required.");
    options.UseSqlServer(connection);
});
builder.Services.AddIdentityCore<Account>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.User.AllowedUserNameCharacters = string.Empty;
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<CatalogDbContext>()
    .AddSignInManager();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AccessPolicies.CurrentAccount, policy => policy
        .RequireAuthenticatedUser().AddRequirements(new CurrentAccountRequirement()))
    .AddPolicy(AccessPolicies.Admin, policy => policy
        .RequireAuthenticatedUser().AddRequirements(new CurrentAccountRequirement(AccountRoles.Admin)));
builder.Services.AddScoped<IAuthorizationHandler, CurrentAccountHandler>();
builder.Services.AddScoped<AccountAccess>();
builder.Services.AddScoped<AccountCommands>();
builder.Services.AddScoped<CatalogReader>();
builder.Services.AddScoped<CatalogCommands>();
builder.Services.AddSignalR();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    if (ApiProblem.BindingCode(context.ProblemDetails.Status) is { } code)
    {
        context.ProblemDetails.Extensions.TryAdd("code", code);
    }
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Catalog:Bootstrap"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<AccountCommands>()
        .BootstrapBobAsync(app.Configuration["BOB_PASSWORD"]);
}

app.UseExceptionHandler();
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api => api.UseStatusCodePages());
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapCatalogEndpoints();
app.MapAccountEndpoints();
app.MapHub<CatalogHub>("/hubs/catalog").AllowAnonymous();

foreach (var route in new[] { "/", "/admin", "/login", "/register" })
{
    app.MapFallbackToFile(route, "index.html");
}

app.Run();

public partial class Program;
