using Npgsql;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace PersonalHealthRecords.Api.Tests.Infrastructure;

/// <summary>
/// One PostgreSQL container per test run; a single migrated app instance on top of it.
/// The default client is authenticated; extra clients can be created per test.
/// </summary>
public sealed class ApiTestFixture : IAsyncLifetime
{
    public const string Username = "test-user";
    public const string Password = "test-password-123";

    private readonly PostgreSqlContainer _dbContainer = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg17")
        .WithDatabase("phr_test")
        .WithUsername("phr")
        .WithPassword("phr")
        .Build();

    private readonly FakeAiServer _aiServer = new();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public HttpClient Client { get; private set; } = null!;

    /// <summary>Isolated blob storage directory for this test run.</summary>
    public string StorageRoot { get; private set; } = string.Empty;

    /// <summary>The fake OpenAI-compatible server the API is pointed at.</summary>
    public FakeAiServer Ai => _aiServer;

    public async Task InitializeAsync()
    {
        await _dbContainer.StartAsync();
        // The vector extension must exist before the first connection opens: Npgsql caches
        // the database's datatype info at first open, after which 'vector' columns cannot bind.
        await using (var connection = new NpgsqlConnection(_dbContainer.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector;", connection);
            await command.ExecuteNonQueryAsync();
        }

        await _aiServer.StartAsync();
        StorageRoot = Path.Combine(Path.GetTempPath(), "phr-test-storage-" + Guid.NewGuid().ToString("N"));

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Default", _dbContainer.GetConnectionString());
                builder.UseSetting("Auth:Username", Username);
                builder.UseSetting("Auth:Password", Password);
                builder.UseSetting("RateLimiting:LoginPermitLimit", "1000");
                builder.UseSetting("Storage:Root", StorageRoot);
                builder.UseSetting("Ai:BaseUrl", _aiServer.BaseUrl);
                builder.UseSetting("Ai:ApiKey", "fake-test-key");
                builder.UseEnvironment("Testing");
            });

        Client = await CreateAuthenticatedClientAsync();
    }

    /// <summary>A client with a fresh (isolated) cookie container that signs in.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = Factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { username = Username, password = Password });
        response.EnsureSuccessStatusCode();
        return client;
    }

    public HttpClient CreateUnauthenticatedClient() => Factory.CreateClient();

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        await _dbContainer.DisposeAsync();
        await _aiServer.DisposeAsync();
        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiTestFixture>;
