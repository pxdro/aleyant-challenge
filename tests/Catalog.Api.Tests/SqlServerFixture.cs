using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Testcontainers.MsSql;

namespace Catalog.Api.Tests;

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server 2022 CU27 GDR2";
}

public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string BobEmail = "bob@email.com";
    public static string TestPassword { get; } = $"Test1!{Guid.NewGuid():N}";

    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU27-GDR2-ubuntu-22.04")
        .WithPassword($"Sql1!{Guid.NewGuid():N}")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var connection = new SqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT CONVERT(nvarchar(50), SERVERPROPERTY('ProductVersion'));", connection);
        Assert.Equal("16.0.4315.2", await command.ExecuteScalarAsync());
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    internal CatalogHost NewHost(bool bootstrap = true)
    {
        var connection = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"catalog_test_{Guid.NewGuid():N}"
        };
        return new CatalogHost(connection.ConnectionString, bootstrap);
    }

    internal static async Task<HttpClient> AsBobAsync(CatalogHost host)
    {
        var client = host.CreateClient();
        await SignInAsync(client, BobEmail, "Admin");
        return client;
    }

    internal static async Task SignInAsync(HttpClient client, string email, string expectedRole)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = TestPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await BodyAsync(response);
        Assert.Equal("Bearer", session.GetProperty("tokenType").GetString());
        Assert.True(session.GetProperty("expiresIn").GetInt32() > 0);
        Assert.Equal(expectedRole, session.GetProperty("role").GetString());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
    }

    internal static async Task AssertProblemAsync(HttpStatusCode status, string code, HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(code, (await BodyAsync(response)).GetProperty("code").GetString());
        }
    }

    internal static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}

internal sealed class CatalogHost(string connectionString, bool bootstrap = true) : WebApplicationFactory<Program>
{
    public string ConnectionString { get; } = connectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Catalog"] = ConnectionString,
                ["Catalog:Bootstrap"] = bootstrap.ToString(),
                ["BOB_PASSWORD"] = SqlServerFixture.TestPassword,
                ["Logging:LogLevel:Default"] = "Warning"
            }));
    }

    public async Task<SqlConnection> ConnectAsync()
    {
        var connection = new SqlConnection(ConnectionString);
        try
        {
            await connection.OpenAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
