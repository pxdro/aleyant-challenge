using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Data.SqlClient;
using static Catalog.Api.Tests.SqlServerFixture;

namespace Catalog.Api.Tests;

[Collection(DatabaseCollection.Name)]
public sealed class CatalogTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task ReadCatalog_OverlappingBranches_IncludesDescendantsOnceAndRetainsTree()
    {
        await using var host = fixture.NewHost();
        using var visitor = host.CreateClient();
        using var bob = await AsBobAsync(host);
        using var response = await visitor.GetAsync("/api/catalog");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var initial = await BodyAsync(response);
        Assert.Equal(7, initial.GetProperty("categories").GetArrayLength());
        Assert.Equal(11, initial.GetProperty("products").GetArrayLength());
        var root = Named(initial, "categories", "Print Products");
        Assert.False(root.TryGetProperty("parentId", out _));
        var business = IdOf(initial, "categories", "Business");
        var essentials = IdOf(initial, "categories", "Business Essentials");
        var marketing = IdOf(initial, "categories", "Marketing Materials");

        await CreateProductAsync(bob, business, "Direct Business Item");
        var overlapping = await ReadAsync(visitor, business, essentials, essentials);
        Assert.Equal(7, overlapping.GetProperty("categories").GetArrayLength());
        Assert.Equal(new[] { "Brochures", "Business Cards", "Direct Business Item", "Envelopes", "Flyers", "Letterheads", "Postcards" },
            ProductNames(overlapping));

        var siblings = await ReadAsync(visitor, essentials, marketing);
        Assert.Equal(new[] { "Brochures", "Business Cards", "Envelopes", "Flyers", "Letterheads", "Postcards" },
            ProductNames(siblings));
        Assert.Empty(ProductNames(await ReadAsync(visitor, Guid.NewGuid())));

        foreach (var invalid in new[] { "", "invalid", Guid.Empty.ToString() })
        {
            await AssertProblemAsync(HttpStatusCode.BadRequest, "validation_error",
                await visitor.GetAsync($"/api/catalog?categoryId={invalid}"));
        }
    }

    [Fact]
    public async Task ReadCatalog_InterleavedCategoryAndProductWrite_ReturnsOneCoherentView()
    {
        await using var host = fixture.NewHost();
        using var visitor = host.CreateClient();
        var initial = await ReadAsync(visitor);
        var beforeCategory = IdOf(initial, "categories", "Business Essentials");
        var product = IdOf(initial, "products", "Business Cards");
        var afterCategory = Guid.NewGuid();

        await using var blocker = await host.ConnectAsync();
        await using var observer = await host.ConnectAsync();
        await using var writer = await host.ConnectAsync();
        await using var blockerTransaction = (SqlTransaction)await blocker.BeginTransactionAsync();
        await using var lockProducts = new SqlCommand(
            "SELECT TOP (1) Id FROM Products WITH (TABLOCKX, HOLDLOCK);", blocker, blockerTransaction);
        Assert.IsType<Guid>(await lockProducts.ExecuteScalarAsync());

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pendingRead = visitor.GetAsync("/api/catalog", deadline.Token);
        var readerSessionId = await WaitForBlockedSessionAsync(observer, blocker.ServerProcessId, deadline.Token);

        // The reader is waiting on Products. This write must wait for its retained locks on Categories.
        await using var move = new SqlCommand("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            INSERT INTO Categories (Id, Name) VALUES (@CategoryId, 'Concurrent destination');
            UPDATE Products SET CategoryId = @CategoryId WHERE Id = @ProductId;
            COMMIT;
            """, writer);
        move.Parameters.Add("@CategoryId", SqlDbType.UniqueIdentifier).Value = afterCategory;
        move.Parameters.Add("@ProductId", SqlDbType.UniqueIdentifier).Value = product;
        var pendingWrite = move.ExecuteNonQueryAsync(deadline.Token);
        Assert.Equal(writer.ServerProcessId, await WaitForBlockedSessionAsync(observer, readerSessionId, deadline.Token));

        await blockerTransaction.RollbackAsync(deadline.Token);
        using var read = await pendingRead;
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var before = await BodyAsync(read);
        await pendingWrite;
        var after = await ReadAsync(visitor);

        AssertCoherent(before);
        AssertCoherent(after);
        Assert.Equal(beforeCategory, Named(before, "products", "Business Cards").GetProperty("categoryId").GetGuid());
        Assert.DoesNotContain(before.GetProperty("categories").EnumerateArray(), row => row.GetProperty("id").GetGuid() == afterCategory);
        Assert.Equal(afterCategory, Named(after, "products", "Business Cards").GetProperty("categoryId").GetGuid());
        Assert.Equal(afterCategory, IdOf(after, "categories", "Concurrent destination"));
    }

    [Fact]
    public async Task MoveProduct_BusinessCards_ChangesOnlyMembershipAndBroadcastsCommittedState()
    {
        await using var host = fixture.NewHost();
        using var visitor = host.CreateClient();
        using var bob = await AsBobAsync(host);
        var initial = await ReadAsync(visitor);
        var essentials = IdOf(initial, "categories", "Business Essentials");
        var marketing = IdOf(initial, "categories", "Marketing Materials");
        var original = Named(initial, "products", "Business Cards");
        var businessCards = original.GetProperty("id").GetGuid();
        Assert.Equal(new[] { "Business Cards", "Envelopes", "Letterheads" }, ProductNames(await ReadAsync(visitor, essentials)));

        await using var hub = new HubConnectionBuilder().WithUrl(new Uri(visitor.BaseAddress!, "/hubs/catalog"), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => host.Server.CreateHandler();
        }).Build();
        var message = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = hub.On("CatalogChanged", async () =>
        {
            try
            {
                message.TrySetResult(await ReadAsync(visitor, marketing));
            }
            catch (Exception exception)
            {
                message.TrySetException(exception);
            }
        });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await hub.StartAsync(deadline.Token);

        using var moved = await bob.PutAsJsonAsync($"/api/products/{businessCards}/category", new { categoryId = marketing });
        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        var fromSignal = await message.Task.WaitAsync(deadline.Token);
        Assert.Equal(new[] { "Brochures", "Business Cards", "Flyers", "Postcards" }, ProductNames(fromSignal));
        Assert.Equal(new[] { "Envelopes", "Letterheads" }, ProductNames(await ReadAsync(visitor, essentials)));
        var current = Named(fromSignal, "products", "Business Cards");
        Assert.Equal(marketing, current.GetProperty("categoryId").GetGuid());
        foreach (var field in new[] { "id", "name", "description", "priceRange", "imageUrl" })
        {
            Assert.Equal(original.GetProperty(field).GetString(), current.GetProperty(field).GetString());
        }

        using var edited = await bob.PutAsJsonAsync($"/api/products/{businessCards}/details",
            new { name = " Business Cards Deluxe ", description = " New finish ", priceRange = " $20 ", imageUrl = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, edited.StatusCode);
        var updated = Named(await ReadAsync(visitor, marketing), "products", "Business Cards Deluxe");
        Assert.Equal(marketing, updated.GetProperty("categoryId").GetGuid());
        Assert.Equal("New finish", updated.GetProperty("description").GetString());
        Assert.False(updated.TryGetProperty("imageUrl", out _));
    }

    [Fact]
    public async Task CreateProduct_ReplayedAfterEditAndDeletion_DoesNotRecreateAndRejectsNewIntent()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        var initial = await ReadAsync(bob);
        var categoryId = IdOf(initial, "categories", "Business");
        var requestId = Guid.NewGuid();
        var command = new { requestId, categoryId, name = " New Product ", description = " Sample ", priceRange = " $20 ", imageUrl = (string?)null };
        using var created = await bob.PostAsJsonAsync("/api/products", command);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await BodyAsync(created)).GetProperty("id").GetGuid();
        Assert.NotEqual(requestId, id);
        Assert.Equal($"/api/products/{id}", created.Headers.Location?.ToString());

        using var edited = await bob.PutAsJsonAsync($"/api/products/{id}/details",
            new { name = "Revised Product", description = "Updated", priceRange = "$20", imageUrl = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, edited.StatusCode);
        using var replay = await bob.PostAsJsonAsync("/api/products", new { requestId, categoryId, name = "New Product",
            description = "Sample", priceRange = "$20", imageUrl = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode);

        using var removed = await bob.DeleteAsync($"/api/products/{id}");
        using var repeatedDelete = await bob.DeleteAsync($"/api/products/{id}");
        using var afterDelete = await bob.PostAsJsonAsync("/api/products", command);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repeatedDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, afterDelete.StatusCode);
        await AssertProblemAsync(HttpStatusCode.Conflict, "create_id_conflict",
            await bob.PostAsJsonAsync("/api/products", new { requestId, categoryId, name = "Different Product",
                description = "Sample", priceRange = "$20", imageUrl = (string?)null }));
        Assert.Equal(11, (await ReadAsync(bob)).GetProperty("products").GetArrayLength());

        var categoryCommand = new { requestId, name = "Fresh root", parentId = (Guid?)null };
        using var reusedAcrossResources = await bob.PostAsJsonAsync("/api/categories", categoryCommand);
        Assert.Equal(HttpStatusCode.Created, reusedAcrossResources.StatusCode);
        var rootId = (await BodyAsync(reusedAcrossResources)).GetProperty("id").GetGuid();
        using var removedRoot = await bob.DeleteAsync($"/api/categories/{rootId}");
        using var replayedRoot = await bob.PostAsJsonAsync("/api/categories", categoryCommand);
        Assert.Equal(HttpStatusCode.NoContent, removedRoot.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, replayedRoot.StatusCode);
        Assert.DoesNotContain((await ReadAsync(bob)).GetProperty("categories").EnumerateArray(),
            category => category.GetProperty("id").GetGuid() == rootId);
    }

    [Fact]
    public async Task CategoryWrites_NameAndOccupancyConflicts_PreserveExistingTree()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        var initial = await ReadAsync(bob);
        var business = IdOf(initial, "categories", "Business");
        var essentials = IdOf(initial, "categories", "Business Essentials");
        var cafe = await CreateCategoryAsync(bob, " Cafe ", business);
        var accented = await CreateCategoryAsync(bob, "Café");
        Assert.NotEqual(cafe, accented);
        await AssertProblemAsync(HttpStatusCode.Conflict, "duplicate_category_name",
            await bob.PostAsJsonAsync("/api/categories", new { requestId = Guid.NewGuid(), name = " cAFE ", parentId = (Guid?)null }));
        await AssertProblemAsync(HttpStatusCode.BadRequest, "validation_error",
            await bob.PutAsJsonAsync($"/api/categories/{cafe}/name", new { name = "   " }));
        await AssertProblemAsync(HttpStatusCode.Conflict, "category_not_empty", await bob.DeleteAsync($"/api/categories/{business}"));
        await AssertProblemAsync(HttpStatusCode.Conflict, "category_not_empty", await bob.DeleteAsync($"/api/categories/{essentials}"));

        using var renamed = await bob.PutAsJsonAsync($"/api/categories/{cafe}/name", new { name = " CAFÉ BAR " });
        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        var renamedTree = await ReadAsync(bob);
        Assert.Equal(business, Named(renamedTree, "categories", "CAFÉ BAR").GetProperty("parentId").GetGuid());
        Assert.Equal(business, Named(renamedTree, "categories", "Business Essentials").GetProperty("parentId").GetGuid());

        using var moved = await bob.PutAsJsonAsync($"/api/categories/{cafe}/parent", new { parentId = (Guid?)null });
        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        Assert.False(Named(await ReadAsync(bob), "categories", "CAFÉ BAR").TryGetProperty("parentId", out _));
    }

    [Fact]
    public async Task CategoryWrites_ConcurrentInverseMoves_CommitOneAndRejectCycle()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        var left = await CreateCategoryAsync(bob, "Left root");
        var right = await CreateCategoryAsync(bob, "Right root");

        var results = await Task.WhenAll(
            bob.PutAsJsonAsync($"/api/categories/{left}/parent", new { parentId = right }),
            bob.PutAsJsonAsync($"/api/categories/{right}/parent", new { parentId = left }));
        using var leftResult = results[0];
        using var rightResult = results[1];
        Assert.Equal(new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict }, results.Select(result => result.StatusCode).Order());
        var conflict = results.Single(result => result.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("category_cycle", (await BodyAsync(conflict)).GetProperty("code").GetString());

        var after = await ReadAsync(bob);
        var (childName, parentName, parentId) = leftResult.StatusCode == HttpStatusCode.NoContent
            ? ("Left root", "Right root", right)
            : ("Right root", "Left root", left);
        Assert.Equal(parentId, Named(after, "categories", childName).GetProperty("parentId").GetGuid());
        Assert.False(Named(after, "categories", parentName).TryGetProperty("parentId", out _));
    }

    [Fact]
    public async Task CategoryWrites_LevelLimit_AppliesToCreationAndEntireMovedSubtree()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        var level = await CreateCategoryAsync(bob, "Level 1");
        for (var i = 2; i <= 9; i++)
        {
            level = await CreateCategoryAsync(bob, $"Level {i}", level);
        }

        var levelTen = await CreateCategoryAsync(bob, "Level 10", level);
        await AssertProblemAsync(HttpStatusCode.Conflict, "category_depth_exceeded",
            await bob.PostAsJsonAsync("/api/categories", new { requestId = Guid.NewGuid(), name = "Level 11", parentId = levelTen }));

        var branch = await CreateCategoryAsync(bob, "Branch root");
        await CreateCategoryAsync(bob, "Branch child", branch);
        await AssertProblemAsync(HttpStatusCode.Conflict, "category_depth_exceeded",
            await bob.PutAsJsonAsync($"/api/categories/{branch}/parent", new { parentId = level }));
        var after = await ReadAsync(bob);
        Assert.False(Named(after, "categories", "Branch root").TryGetProperty("parentId", out _));
        Assert.Equal(branch, Named(after, "categories", "Branch child").GetProperty("parentId").GetGuid());
    }

    [Fact]
    public async Task CatalogRequests_InvalidBindingOrMissingTarget_ReturnsContractStatus()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        var category = IdOf(await ReadAsync(bob), "categories", "Business");
        var product = IdOf(await ReadAsync(bob), "products", "Business Cards");

        await AssertProblemAsync(HttpStatusCode.BadRequest, "validation_error",
            await bob.PutAsJsonAsync($"/api/categories/{category}/parent", new { }));
        await AssertProblemAsync(HttpStatusCode.BadRequest, "validation_error",
            await bob.PutAsJsonAsync($"/api/products/{product}/details", new { name = "Name", description = "Description", priceRange = "$20" }));
        await AssertProblemAsync(HttpStatusCode.BadRequest, "validation_error", await bob.DeleteAsync("/api/categories/not-a-uuid"));
        await AssertProblemAsync(HttpStatusCode.BadRequest, "validation_error",
            await bob.PostAsync("/api/categories", new StringContent("{", Encoding.UTF8, "application/json")));
        await AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type",
            await bob.PostAsync("/api/categories", new StringContent("{}", Encoding.UTF8, "text/plain")));

        await AssertProblemAsync(HttpStatusCode.NotFound, "not_found",
            await bob.PutAsJsonAsync($"/api/products/{Guid.NewGuid()}/category", new { categoryId = category }));
        await AssertProblemAsync(HttpStatusCode.NotFound, "not_found",
            await bob.PutAsJsonAsync($"/api/products/{product}/category", new { categoryId = Guid.NewGuid() }));
        await AssertProblemAsync(HttpStatusCode.Conflict, "category_cycle",
            await bob.PutAsJsonAsync($"/api/categories/{category}/parent", new { parentId = category }));
    }

    [Fact]
    public async Task CatalogWrite_LockTimeout_ReturnsRetryableProblemWithoutChangingData()
    {
        await using var host = fixture.NewHost();
        using var bob = await AsBobAsync(host);
        await using var connection = await host.ConnectAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using var command = new SqlCommand("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = 'CatalogWrites', @LockMode = 'Exclusive',
                 @LockOwner = 'Transaction', @LockTimeout = 0;
            SELECT @result;
            """, connection, transaction);
        Assert.Equal(0, await command.ExecuteScalarAsync());
        var request = new { requestId = Guid.NewGuid(), name = "After lock", parentId = (Guid?)null };
        await AssertProblemAsync(HttpStatusCode.ServiceUnavailable, "catalog_busy", await bob.PostAsJsonAsync("/api/categories", request));
        await transaction.RollbackAsync();

        Assert.Equal(7, (await ReadAsync(bob)).GetProperty("categories").GetArrayLength());
        using var retry = await bob.PostAsJsonAsync("/api/categories", request);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    internal static async Task<JsonElement> ReadAsync(HttpClient client, params Guid[] ids)
    {
        var query = string.Join('&', ids.Select(id => $"categoryId={id:D}"));
        using var response = await client.GetAsync(query.Length == 0 ? "/api/catalog" : $"/api/catalog?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await BodyAsync(response);
    }

    internal static JsonElement Named(JsonElement catalog, string collection, string name) =>
        catalog.GetProperty(collection).EnumerateArray().Single(row => row.GetProperty("name").GetString() == name);

    internal static Guid IdOf(JsonElement catalog, string collection, string name) =>
        Named(catalog, collection, name).GetProperty("id").GetGuid();

    private static void AssertCoherent(JsonElement response)
    {
        var categories = response.GetProperty("categories").EnumerateArray()
            .Select(row => row.GetProperty("id").GetGuid()).ToHashSet();
        Assert.All(response.GetProperty("products").EnumerateArray(),
            row => Assert.Contains(row.GetProperty("categoryId").GetGuid(), categories));
    }

    private static async Task<int> WaitForBlockedSessionAsync(SqlConnection observer, int blocker, CancellationToken cancellationToken)
    {
        await using var query = new SqlCommand("""
            SELECT TOP (1) CONVERT(int, session_id)
            FROM sys.dm_exec_requests
            WHERE database_id = DB_ID() AND blocking_session_id = @Blocker AND wait_type LIKE 'LCK[_]M[_]%';
            """, observer);
        query.Parameters.Add("@Blocker", SqlDbType.Int).Value = blocker;
        while (true)
        {
            if (await query.ExecuteScalarAsync(cancellationToken) is int sessionId)
            {
                return sessionId;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(40), cancellationToken);
        }
    }

    private static string?[] ProductNames(JsonElement catalog) =>
        catalog.GetProperty("products").EnumerateArray().Select(row => row.GetProperty("name").GetString()).Order().ToArray();

    private static async Task<Guid> CreateCategoryAsync(HttpClient bob, string name, Guid? parentId = null)
    {
        using var response = await bob.PostAsJsonAsync("/api/categories", new { requestId = Guid.NewGuid(), name, parentId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await BodyAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task CreateProductAsync(HttpClient bob, Guid categoryId, string name)
    {
        using var response = await bob.PostAsJsonAsync("/api/products", new { requestId = Guid.NewGuid(), categoryId, name,
            description = "Sample product", priceRange = "$20", imageUrl = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
