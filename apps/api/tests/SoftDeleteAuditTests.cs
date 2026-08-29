using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class SoftDeleteAuditTests(ApiTestFixture fixture)
{
    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));

    private static CreateRecordRequest Request(string title) => new(
        RecordType.Note,
        title,
        At(2026, 4, 1),
        RecordedAt: null,
        Provider: null,
        Facility: null,
        Summary: null,
        Source: RecordSource.SelfEntered,
        Tags: null);

    private async Task<List<AuditEvent>> AuditEventsAsync(Guid recordId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditEvents
            .Where(a => a.EntityType == "MedicalRecord" && a.EntityId == recordId)
            .OrderBy(a => a.At)
            .ToListAsync();
    }

    [Fact]
    public async Task Delete_hides_record_restore_brings_it_back()
    {
        var marker = Guid.NewGuid().ToString("N");
        var title = $"Trash {marker}";
        var created = await RecordCrudTests.CreateAsync(fixture.Client, Request(title));

        var delete = await fixture.Client.DeleteAsync($"/api/records/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var active = await fixture.Client.GetFromJsonAsync<PagedResult<RecordDto>>(
            $"/api/records?q={Uri.EscapeDataString(marker)}", Json.Options);
        Assert.NotNull(active);
        Assert.DoesNotContain(active.Items, r => r.Title == title);

        var trashed = await fixture.Client.GetFromJsonAsync<PagedResult<RecordDto>>(
            $"/api/records?q={Uri.EscapeDataString(marker)}&status=Deleted", Json.Options);
        Assert.NotNull(trashed);
        Assert.Contains(trashed.Items, r => r.Title == title);

        var restore = await fixture.Client.PostAsync($"/api/records/{created.Id}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        var restored = await restore.Content.ReadFromJsonAsync<RecordDto>(Json.Options);
        Assert.NotNull(restored);
        Assert.Null(restored.DeletedAt);

        var activeAgain = await fixture.Client.GetFromJsonAsync<PagedResult<RecordDto>>(
            $"/api/records?q={Uri.EscapeDataString(marker)}", Json.Options);
        Assert.NotNull(activeAgain);
        Assert.Contains(activeAgain.Items, r => r.Title == title);
    }

    [Fact]
    public async Task Purge_requires_delete_first_and_removes_the_record()
    {
        var marker = Guid.NewGuid().ToString("N");
        var title = $"Purge {marker}";
        var created = await RecordCrudTests.CreateAsync(fixture.Client, Request(title));

        // Purging an active record is rejected.
        var tooEarly = await fixture.Client.PostAsync($"/api/records/{created.Id}/purge", null);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);

        await fixture.Client.DeleteAsync($"/api/records/{created.Id}");
        var purge = await fixture.Client.PostAsync($"/api/records/{created.Id}/purge", null);
        Assert.Equal(HttpStatusCode.NoContent, purge.StatusCode);

        var gone = await fixture.Client.GetAsync($"/api/records/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task Meaningful_actions_are_audited()
    {
        var marker = Guid.NewGuid().ToString("N");
        var created = await RecordCrudTests.CreateAsync(fixture.Client, Request($"Audit {marker}"));

        var update = Request($"Audit edited {marker}") with { Provider = "Dr. Audited" };
        await fixture.Client.PutAsJsonAsync($"/api/records/{created.Id}", update, Json.Options);
        await fixture.Client.DeleteAsync($"/api/records/{created.Id}");
        await fixture.Client.PostAsync($"/api/records/{created.Id}/restore", null);
        await fixture.Client.DeleteAsync($"/api/records/{created.Id}");
        await fixture.Client.PostAsync($"/api/records/{created.Id}/purge", null);

        var events = await AuditEventsAsync(created.Id);
        var actions = events.Select(e => e.Action).ToArray();

        Assert.Equal(
            ["record.created", "record.updated", "record.deleted", "record.restored", "record.deleted", "record.purged"],
            actions);
        Assert.All(events, e => Assert.Equal(ApiTestFixture.Username, e.Actor));
        Assert.Equal("MedicalRecord", events[0].EntityType);
    }

    [Fact]
    public async Task Update_audit_records_which_fields_changed()
    {
        var marker = Guid.NewGuid().ToString("N");
        var created = await RecordCrudTests.CreateAsync(fixture.Client, Request($"Audit detail {marker}"));

        var update = Request($"Audit detail {marker} renamed") with { Facility = "New Facility" };
        await fixture.Client.PutAsJsonAsync($"/api/records/{created.Id}", update, Json.Options);

        var events = await AuditEventsAsync(created.Id);
        var updated = events.Single(e => e.Action == "record.updated");
        var details = JsonNode.Parse(updated.Details!)!.AsObject();
        var changed = details["changed"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray();

        Assert.Equal(["facility", "title"], changed.Order());
    }
}
