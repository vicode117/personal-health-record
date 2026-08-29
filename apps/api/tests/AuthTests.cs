using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class AuthTests(ApiTestFixture fixture)
{
    private const string RecordsUrl = "/api/records";

    [Fact]
    public async Task Records_require_authentication()
    {
        var client = fixture.CreateUnauthenticatedClient();
        var response = await client.GetAsync(RecordsUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_reports_authentication_state()
    {
        var anonymous = fixture.CreateUnauthenticatedClient();
        var unauthenticated = await anonymous.GetFromJsonAsync<JsonDocument>("/api/auth/me");
        Assert.False(unauthenticated!.RootElement.GetProperty("authenticated").GetBoolean());

        var authenticated = await fixture.Client.GetFromJsonAsync<JsonDocument>("/api/auth/me");
        Assert.True(authenticated!.RootElement.GetProperty("authenticated").GetBoolean());
        Assert.Equal(ApiTestFixture.Username, authenticated.RootElement.GetProperty("username").GetString());
    }

    [Fact]
    public async Task Login_with_wrong_password_is_rejected()
    {
        var client = fixture.CreateUnauthenticatedClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { username = ApiTestFixture.Username, password = "wrong-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Invalid username or password.", problem!.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Login_with_unknown_user_is_rejected_with_same_message()
    {
        var client = fixture.CreateUnauthenticatedClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { username = "no-such-user", password = "whatever" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Equal("Invalid username or password.", problem!.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Login_with_missing_fields_returns_validation_problem()
    {
        var client = fixture.CreateUnauthenticatedClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task Logout_invalidates_the_session()
    {
        var client = await fixture.CreateAuthenticatedClientAsync();

        var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var afterLogout = await client.GetAsync(RecordsUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task OpenApi_document_is_available()
    {
        var client = fixture.CreateUnauthenticatedClient();
        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var document = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.True(document!.RootElement.TryGetProperty("paths", out var paths));
        Assert.True(paths.TryGetProperty("/api/records", out _));
        Assert.True(paths.TryGetProperty("/api/auth/login", out _));
    }
}
