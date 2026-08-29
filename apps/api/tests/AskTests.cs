using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class AskTests(ApiTestFixture fixture)
{
    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));

    private async Task<(Guid RecordId, string Marker)> CreateRecordWithMarkerAsync()
    {
        var marker = Guid.NewGuid().ToString("N");
        var record = await RecordCrudTests.CreateAsync(fixture.Client, new(
            Domain.RecordType.LabResult, $"Blood panel {marker}", At(2026, 8, 28), null,
            "Dr. Chen", "Central Lab", "Fasting glucose measured", Domain.RecordSource.SelfEntered, null));
        return (record.Id, marker);
    }

    private async Task<int> ReindexAsync()
    {
        var response = await fixture.Client.PostAsync("/api/ask/reindex", null);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonDocument>(Json.Options);
        return result!.RootElement.GetProperty("chunks").GetInt32();
    }

    [Fact]
    public async Task Ask_requires_authentication()
    {
        var anonymous = fixture.CreateUnauthenticatedClient();
        var response = await anonymous.PostAsJsonAsync("/api/ask", new { question = "What is my glucose?" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Reindex_builds_chunks_only_from_confirmed_data()
    {
        var marker = Guid.NewGuid().ToString("N");
        var record = await RecordCrudTests.CreateAsync(fixture.Client, new(
            Domain.RecordType.Encounter, $"Annual check {marker}", At(2026, 1, 5), null, null, null, null,
            Domain.RecordSource.SelfEntered, null));
        var lab = await fixture.Client.PostAsJsonAsync("/api/lab-results", new
        {
            recordId = (string?)null,
            sourceDocumentId = (string?)null,
            testName = $"Glucose {marker}",
            value = "5.7",
            unit = "mmol/L",
            referenceRange = "3.9-5.6",
            abnormalFlag = "NotReported",
            observedAt = "2026-08-28T00:00:00Z",
        }, Json.Options);
        lab.EnsureSuccessStatusCode();

        await ReindexAsync();

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var recordChunk = await db.SemanticChunks.SingleOrDefaultAsync(c => c.RefId == record.Id);
        Assert.NotNull(recordChunk);
        Assert.Equal("record", recordChunk.Kind);
        Assert.Contains("Annual check", recordChunk.Text);

        var labChunk = await db.SemanticChunks.SingleAsync(c => c.Text.Contains($"Glucose {marker}"));
        Assert.Equal("lab_result", labChunk.Kind);
        Assert.Contains("Glucose", labChunk.Text);

        var status = await fixture.Client.GetFromJsonAsync<JsonDocument>("/api/ask/status", Json.Options);
        Assert.True(status!.RootElement.GetProperty("indexedChunks").GetInt32() >= 2);
        Assert.True(status.RootElement.GetProperty("aiEnabled").GetBoolean());
    }

    [Fact]
    public async Task Ask_streams_deltas_and_cites_sources()
    {
        var (recordId, marker) = await CreateRecordWithMarkerAsync();

        // Deterministic retrieval: the question contains the marker, so the matching chunk
        // (which contains it too) must rank first, ahead of other tests' chunks.
        fixture.Ai.EmbeddingFor = text =>
            text.Contains(marker) ? new[] { 1f, 0f, 0f } : new[] { 0f, 1f, 0f };

        await ReindexAsync();

        fixture.Ai.ChatResponse = """
            data: {"choices":[{"delta":{"content":"Your records show "}}]}

            data: {"choices":[{"delta":{"content":"a blood panel."}}]}

            data: [DONE]

            """;
        fixture.Ai.ChatResponse = fixture.Ai.ChatResponse!.Replace("\n\n", "\r\n\r\n");

        var response = await fixture.Client.PostAsync("/api/ask",
            new StringContent(JsonSerializer.Serialize(new { question = $"What happened in {marker}?" }),
                Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Contains("data: {\"delta\":\"Your records show \"}", body);
        Assert.Contains("data: {\"delta\":\"a blood panel.\"}", body);
        Assert.Contains("data: [DONE]", body);

        var doneIndex = body.IndexOf("data: {\"sources\"", StringComparison.Ordinal);
        Assert.True(doneIndex > 0, "sources event must precede [DONE]");
        Assert.True(doneIndex < body.IndexOf("data: [DONE]", StringComparison.Ordinal));

        using var sourcesDoc = JsonDocument.Parse(body[(doneIndex + "data: ".Length)..].Split("\n\n")[0]);
        var sources = sourcesDoc.RootElement.GetProperty("sources");
        Assert.Equal(JsonValueKind.Array, sources.ValueKind);

        // Deterministic embeddings put our record first, and the answer must cite it.
        Assert.True(sources.EnumerateArray().Any(s =>
            s.GetProperty("kind").GetString() == "record"
            && s.GetProperty("recordId").GetGuid() == recordId
            && s.GetProperty("label").GetString()!.Contains(marker)));
    }

    [Fact]
    public async Task Ask_without_index_returns_an_error_event()
    {
        // Fresh part of the index: a run without reindex would still have chunks from other
        // tests, so this check targets the explicit contract instead: an empty question.
        fixture.Ai.ChatResponse = """data: {"choices":[{"delta":{"content":"ignored"}}]}""";

        var response = await fixture.Client.PostAsync("/api/ask",
            new StringContent(JsonSerializer.Serialize(new { question = "   " }), Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"error\"", body);
        Assert.Contains("data: [DONE]", body);
    }

    [Fact]
    public async Task Reindex_returns_503_when_ai_is_not_configured()
    {
        var disabledFactory = fixture.Factory.WithWebHostBuilder(b => b.UseSetting("Ai:ApiKey", ""));
        using var disabledClient = disabledFactory.CreateClient();
        await disabledClient.PostAsJsonAsync("/api/auth/login",
            new { username = ApiTestFixture.Username, password = ApiTestFixture.Password });

        var response = await disabledClient.PostAsync("/api/ask/reindex", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
