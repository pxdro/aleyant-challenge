using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using static Catalog.Api.Tests.CatalogTests;
using static Catalog.Api.Tests.SqlServerFixture;

namespace Catalog.Api.Tests;

[Collection(DatabaseCollection.Name)]
public sealed class AccountTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Register_NormalizedEmail_CreatesUserAndRejectsDuplicate()
    {
        await using var host = fixture.NewHost();
        using var visitor = host.CreateClient();
        var id = await RegisterAsync(visitor, "  Customer@example.com  ");
        await AssertProblemAsync(HttpStatusCode.Conflict, "duplicate_email", await visitor.PostAsJsonAsync("/api/auth/register",
            new { email = "customer@EXAMPLE.com", password = TestPassword }));
        await AssertProblemAsync(HttpStatusCode.Unauthorized, "invalid_credentials", await visitor.PostAsJsonAsync("/api/auth/login",
            new { email = "Customer@example.com", password = "WrongPassword1!" }));

        using var anonymousAccess = await visitor.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousAccess.StatusCode);
        await SignInAsync(visitor, "customer@example.com", "User");
        using var me = await visitor.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.True(me.Headers.CacheControl?.NoStore);
        var identity = await BodyAsync(me);
        Assert.Equal(id, identity.GetProperty("id").GetGuid());
        Assert.Equal("Customer@example.com", identity.GetProperty("email").GetString());

        using var cannotList = await visitor.GetAsync("/api/admin/users");
        using var cannotWrite = await visitor.PostAsJsonAsync("/api/categories",
            new { requestId = Guid.NewGuid(), name = "Unprivileged", parentId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Forbidden, cannotList.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, cannotWrite.StatusCode);

        await using var connection = await host.ConnectAsync();
        await using var query = new SqlCommand("SELECT PasswordHash FROM AspNetUsers WHERE Id = @Id;", connection);
        query.Parameters.AddWithValue("@Id", id);
        var hash = Assert.IsType<string>(await query.ExecuteScalarAsync());
        Assert.True(hash.Length > 0 && !string.Equals(hash, TestPassword, StringComparison.Ordinal),
            "The stored value must have the shape of a password hash.");
    }

    [Fact]
    public async Task Register_ConcurrentNormalizedEmail_CreatesOneAccountAndRejectsTheOther()
    {
        await using var host = fixture.NewHost();
        using var visitor = host.CreateClient();
        var results = await Task.WhenAll(
            visitor.PostAsJsonAsync("/api/auth/register", new { email = "Concurrent@example.com", password = TestPassword }),
            visitor.PostAsJsonAsync("/api/auth/register", new { email = "concurrent@EXAMPLE.com", password = TestPassword }));
        using var first = results[0];
        using var second = results[1];
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, results.Select(result => result.StatusCode).Order());
        await AssertProblemAsync(HttpStatusCode.Conflict, "duplicate_email",
            results.Single(result => result.StatusCode == HttpStatusCode.Conflict));

        using var bob = await AsBobAsync(host);
        using var directory = await bob.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, directory.StatusCode);
        var stored = Assert.Single((await BodyAsync(directory)).EnumerateArray(), account => string.Equals(
            account.GetProperty("email").GetString(), "concurrent@example.com", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("User", stored.GetProperty("role").GetString());
    }

    [Fact]
    public async Task AccountAccess_PromotedDemotedAndDeleted_RejectsOldTickets()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        using var oldUser = host.CreateClient();
        using var asAdmin = host.CreateClient();
        const string email = "new-admin@example.com";
        var id = await RegisterAsync(oldUser, email);
        await SignInAsync(oldUser, email, "User");

        using var promoted = await SetRoleAsync(bob, id, "Admin");
        Assert.Equal(HttpStatusCode.NoContent, promoted.StatusCode);
        using var oldAccess = await oldUser.GetAsync("/api/admin/users");
        using var staleUser = await oldUser.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Forbidden, oldAccess.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, staleUser.StatusCode);

        await SignInAsync(asAdmin, email, "Admin");
        using var directory = await asAdmin.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, directory.StatusCode);
        Assert.True(directory.Headers.CacheControl?.NoStore);
        var admins = (await BodyAsync(directory)).EnumerateArray().ToArray();
        Assert.Equal(2, admins.Length);
        Assert.All(admins, row =>
        {
            Assert.Equal("Admin", row.GetProperty("role").GetString());
            Assert.Equal(3, row.EnumerateObject().Count());
        });

        using var demoted = await SetRoleAsync(bob, id, "User");
        Assert.Equal(HttpStatusCode.NoContent, demoted.StatusCode);
        using var staleAdmin = await asAdmin.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, staleAdmin.StatusCode);
        using var returnedToUser = await oldUser.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Forbidden, returnedToUser.StatusCode);

        await SignInAsync(oldUser, email, "User");
        using var deleted = await bob.DeleteAsync($"/api/admin/users/{id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var deletedMe = await oldUser.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Forbidden, deletedMe.StatusCode);
        await AssertProblemAsync(HttpStatusCode.Unauthorized, "invalid_credentials", await oldUser.PostAsJsonAsync("/api/auth/login",
            new { email, password = TestPassword }));
    }

    [Fact]
    public async Task AdminWrites_ConcurrentSelfDeletion_PreservesOneAdministrator()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        using var other = host.CreateClient();
        var bobId = await CurrentIdAsync(bob);
        await AssertProblemAsync(HttpStatusCode.Conflict, "last_admin", await SetRoleAsync(bob, bobId, "User"));
        await AssertProblemAsync(HttpStatusCode.Conflict, "last_admin", await bob.DeleteAsync($"/api/admin/users/{bobId}"));

        const string email = "second-admin@example.com";
        var otherId = await RegisterAsync(other, email);
        using var promoted = await SetRoleAsync(bob, otherId, "Admin");
        Assert.Equal(HttpStatusCode.NoContent, promoted.StatusCode);
        await SignInAsync(other, email, "Admin");

        var results = await Task.WhenAll(bob.DeleteAsync($"/api/admin/users/{bobId}"),
            other.DeleteAsync($"/api/admin/users/{otherId}"));
        using var bobDelete = results[0];
        using var otherDelete = results[1];
        Assert.Equal(new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict }, results.Select(response => response.StatusCode).Order());
        var (survivor, conflict, survivorId) = bobDelete.StatusCode == HttpStatusCode.Conflict
            ? (bob, bobDelete, bobId)
            : (other, otherDelete, otherId);
        Assert.Equal("last_admin", (await BodyAsync(conflict)).GetProperty("code").GetString());
        using var directory = await survivor.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, directory.StatusCode);
        var admin = Assert.Single((await BodyAsync(directory)).EnumerateArray());
        Assert.Equal(survivorId, admin.GetProperty("id").GetGuid());
        Assert.Equal("Admin", admin.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Bootstrap_OnSameDatabase_PreservesCatalogEditsAndBobDeletion()
    {
        await using var original = fixture.NewHost();
        using var bob = await AsBobAsync(original);
        using var other = original.CreateClient();
        var bobId = await CurrentIdAsync(bob);
        var catalog = await ReadAsync(bob);
        var spelling = IdOf(catalog, "categories", "Business Essentials");
        var removedProduct = IdOf(catalog, "products", "Letterheads");
        using var rename = await bob.PutAsJsonAsync($"/api/categories/{spelling}/name", new { name = "Essentials renamed" });
        using var removal = await bob.DeleteAsync($"/api/products/{removedProduct}");
        Assert.Equal(HttpStatusCode.NoContent, rename.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removal.StatusCode);

        const string email = "survivor@example.com";
        var otherId = await RegisterAsync(other, email);
        using var promoted = await SetRoleAsync(bob, otherId, "Admin");
        Assert.Equal(HttpStatusCode.NoContent, promoted.StatusCode);
        await SignInAsync(other, email, "Admin");
        using var removedBob = await other.DeleteAsync($"/api/admin/users/{bobId}");
        Assert.Equal(HttpStatusCode.NoContent, removedBob.StatusCode);

        var previousAuthorization = other.DefaultRequestHeaders.Authorization;
        await original.DisposeAsync();
        await using var restarted = new CatalogHost(original.ConnectionString);
        using var after = restarted.CreateClient();
        after.DefaultRequestHeaders.Authorization = previousAuthorization;
        using var previousTicket = await after.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, previousTicket.StatusCode);
        await SignInAsync(after, email, "Admin");
        await AssertProblemAsync(HttpStatusCode.Unauthorized, "invalid_credentials",
            await after.PostAsJsonAsync("/api/auth/login", new { email = BobEmail, password = TestPassword }));

        var afterCatalog = await ReadAsync(after);
        Assert.Equal(spelling, IdOf(afterCatalog, "categories", "Essentials renamed"));
        Assert.Equal(7, afterCatalog.GetProperty("categories").GetArrayLength());
        Assert.Equal(10, afterCatalog.GetProperty("products").GetArrayLength());
        Assert.DoesNotContain(afterCatalog.GetProperty("products").EnumerateArray(), row => row.GetProperty("id").GetGuid() == removedProduct);
    }

    [Fact]
    public void Bootstrap_Disabled_StartsWithoutTouchingAnUnreachableDatabase()
    {
        const string connection = "Server=127.0.0.1,1;Database=catalog_bootstrap_disabled;Integrated Security=True";
        using var host = new CatalogHost(connection, bootstrap: false);
        using var client = host.CreateClient();
        Assert.NotNull(client.BaseAddress);
    }

    private static async Task<Guid> RegisterAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/register", new { email, password = TestPassword, role = "Admin" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var registered = await BodyAsync(response);
        Assert.Equal("User", registered.GetProperty("role").GetString());
        return registered.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CurrentIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await BodyAsync(response)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> SetRoleAsync(HttpClient admin, Guid id, string role) =>
        admin.PutAsJsonAsync($"/api/admin/users/{id}/role", new { role });
}
