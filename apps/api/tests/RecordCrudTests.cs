using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class RecordCrudTests(ApiTestFixture fixture)
{
    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));

    private static CreateRecordRequest ValidRequest(string title = "Blood test", string? tag = "blood") => new(
        RecordType.LabResult,
        title,
        At(2026, 8, 28),
        RecordedAt: null,
        Provider: "Dr. Chen",
        Facility: "Central Lab",
        Summary: "Annual blood panel",
        Source: RecordSource.SelfEntered,
        Tags: tag is null ? null : [tag]);

    [Fact]
    public async Task Create_returns_created_record_with_provenance()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/records", ValidRequest(), Json.Options);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var record = await response.Content.ReadFromJsonAsync<RecordDto>(Json.Options);
        Assert.NotNull(record);
        Assert.Equal("Blood test", record.Title);
        Assert.Equal(RecordType.LabResult, record.RecordType);
        Assert.Equal(RecordSource.SelfEntered, record.Source);
        Assert.Equal(At(2026, 8, 28), record.OccurredAt);
        Assert.Equal(["Blood"], record.Tags);
        Assert.Equal(ApiTestFixture.Username, record.CreatedBy);
        Assert.Null(record.UpdatedAt);
        Assert.Null(record.DeletedAt);
    }

    [Fact]
    public async Task Get_by_id_returns_the_record()
    {
        var created = await CreateAsync(fixture.Client, ValidRequest(title: "Get by id record"));

        var response = await fixture.Client.GetAsync($"/api/records/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var record = await response.Content.ReadFromJsonAsync<RecordDto>(Json.Options);
        Assert.NotNull(record);
        Assert.Equal(created.Id, record.Id);
        Assert.Equal("Dr. Chen", record.Provider);
    }

    [Fact]
    public async Task Get_unknown_id_returns_404()
    {
        var response = await fixture.Client.GetAsync($"/api/records/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_changes_fields_and_sets_updated_by()
    {
        var created = await CreateAsync(fixture.Client, ValidRequest(title: "Before update"));

        var update = new UpdateRecordRequest(
            RecordType.Encounter,
            "After update",
            At(2026, 7, 1),
            RecordedAt: At(2026, 7, 2),
            Provider: "Dr. Patel",
            Facility: "Westside Clinic",
            Summary: "Follow-up visit",
            Source: RecordSource.ImportedDocument,
            Tags: ["visit", "follow-up"]);
        var response = await fixture.Client.PutAsJsonAsync($"/api/records/{created.Id}", update, Json.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var record = await response.Content.ReadFromJsonAsync<RecordDto>(Json.Options);
        Assert.NotNull(record);
        Assert.Equal("After update", record.Title);
        Assert.Equal(RecordType.Encounter, record.RecordType);
        Assert.Equal(RecordSource.ImportedDocument, record.Source);
        Assert.Equal(["follow-up", "visit"], record.Tags);
        Assert.Equal(ApiTestFixture.Username, record.UpdatedBy);
        Assert.NotNull(record.UpdatedAt);
    }

    [Fact]
    public async Task Create_deduplicates_tags_case_insensitively()
    {
        var request = ValidRequest(title: "Tag dedupe record");
        var withDuplicates = request with { Tags = ["Blood", "BLOOD", "blood"] };

        var response = await fixture.Client.PostAsJsonAsync("/api/records", withDuplicates, Json.Options);

        response.EnsureSuccessStatusCode();
        var record = await response.Content.ReadFromJsonAsync<RecordDto>(Json.Options);
        Assert.NotNull(record);
        Assert.Equal(["Blood"], record.Tags);
    }

    internal static async Task<RecordDto> CreateAsync(HttpClient client, CreateRecordRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/records", request, Json.Options);
        response.EnsureSuccessStatusCode();
        var record = await response.Content.ReadFromJsonAsync<RecordDto>(Json.Options);
        Assert.NotNull(record);
        return record;
    }
}
