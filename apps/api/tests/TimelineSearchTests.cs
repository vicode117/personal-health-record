using System.Net;
using System.Net.Http.Json;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class TimelineSearchTests(ApiTestFixture fixture)
{
    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));

    private static CreateRecordRequest Request(
        string title,
        RecordType type = RecordType.Encounter,
        DateTimeOffset? occurredAt = null,
        string? provider = null,
        string? facility = null,
        string? summary = null,
        string[]? tags = null) => new(
        type,
        title,
        occurredAt ?? At(2026, 1, 1),
        RecordedAt: null,
        Provider: provider,
        Facility: facility,
        Summary: summary,
        Source: RecordSource.SelfEntered,
        Tags: tags);

    private async Task<PagedResult<RecordDto>> ListAsync(string query = "")
    {
        var response = await fixture.Client.GetAsync("/api/records" + query);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<PagedResult<RecordDto>>(Json.Options);
        Assert.NotNull(page);
        return page;
    }

    private static bool Contains(PagedResult<RecordDto> page, string title) =>
        page.Items.Any(r => r.Title == title);

    [Fact]
    public async Task Timeline_orders_by_occurred_at_descending()
    {
        var marker = Guid.NewGuid().ToString("N");
        var titles = new[] { $"RX {marker} old", $"RX {marker} middle", $"RX {marker} new" };
        await RecordCrudTests.CreateAsync(fixture.Client, Request(titles[0], occurredAt: At(2025, 1, 1)));
        await RecordCrudTests.CreateAsync(fixture.Client, Request(titles[1], occurredAt: At(2026, 3, 1)));
        await RecordCrudTests.CreateAsync(fixture.Client, Request(titles[2], occurredAt: At(2026, 8, 1)));

        var page = await ListAsync($"?q={Uri.EscapeDataString(marker)}&pageSize=100");

        var indices = titles.Select(t => page.Items.ToList().FindIndex(r => r.Title == t)).ToList();
        Assert.All(indices, i => Assert.True(i >= 0, "record missing from timeline"));
        Assert.True(indices[0] > indices[1] && indices[1] > indices[2], "timeline must be newest first");
    }

    [Fact]
    public async Task Search_matches_title_summary_provider_facility_and_tags()
    {
        var marker = Guid.NewGuid().ToString("N");
        var title = $"Imaging {marker}";
        await RecordCrudTests.CreateAsync(fixture.Client, Request(
            title,
            type: RecordType.ImagingReport,
            provider: $"Dr. imaging-{marker}",
            facility: $"Facility {marker}",
            summary: $"Findings unremarkable {marker}",
            tags: [$"tag-{marker}"]));

        // Title
        Assert.True(Contains(await ListAsync($"?q={Uri.EscapeDataString($"imaging {marker}")}"), title), "search by title");
        // Summary (a phrase that appears only in the summary text)
        Assert.True(Contains(await ListAsync($"?q={Uri.EscapeDataString($"unremarkable {marker}")}"), title), "search by summary");
        // Provider
        Assert.True(Contains(await ListAsync($"?q={Uri.EscapeDataString($"IMAGING-{marker}")}"), title), "search by provider (case-insensitive)");
        // Facility
        Assert.True(Contains(await ListAsync($"?q={Uri.EscapeDataString(marker)}&facility=Facility"), title), "filter by facility");
        // Tag
        Assert.True(Contains(await ListAsync($"?q={Uri.EscapeDataString($"tag-{marker}")}"), title), "search by tag name");

        // Non-matching query must not return the record.
        var other = marker + "-zzz-not-present";
        Assert.False(Contains(await ListAsync($"?q={Uri.EscapeDataString(other)}"), title), "search must exclude non-matching records");
    }

    [Fact]
    public async Task Filters_narrow_by_type_date_range_and_tag()
    {
        var marker = Guid.NewGuid().ToString("N");
        var lab = $"Lab {marker}";
        var visit = $"Visit {marker}";
        await RecordCrudTests.CreateAsync(fixture.Client, Request(
            lab, type: RecordType.LabResult, occurredAt: At(2026, 2, 1), tags: [$"labtag-{marker}"]));
        await RecordCrudTests.CreateAsync(fixture.Client, Request(
            visit, type: RecordType.Encounter, occurredAt: At(2026, 6, 1)));

        var typeFiltered = await ListAsync($"?type=LabResult&q={Uri.EscapeDataString(marker)}");
        Assert.True(Contains(typeFiltered, lab));
        Assert.False(Contains(typeFiltered, visit), "type filter must exclude other types");

        var dateFiltered = await ListAsync($"?q={Uri.EscapeDataString(marker)}&from=2026-02-01T00:00:00Z&to=2026-02-28T23:59:59Z");
        Assert.True(Contains(dateFiltered, lab));
        Assert.False(Contains(dateFiltered, visit), "date filter must exclude other dates");

        var tags = await fixture.Client.GetFromJsonAsync<List<TagDto>>("/api/tags", Json.Options);
        Assert.NotNull(tags);
        var labTag = tags.Single(t => t.Name == $"labtag-{marker}");
        var tagFiltered = await ListAsync($"?tag={labTag.Id}");
        Assert.True(Contains(tagFiltered, lab));
        Assert.False(Contains(tagFiltered, visit));
    }

    [Fact]
    public async Task Pagination_respects_page_size_and_total()
    {
        var marker = Guid.NewGuid().ToString("N");
        for (var i = 0; i < 3; i++)
        {
            await RecordCrudTests.CreateAsync(fixture.Client, Request($"Paged {marker} {i}"));
        }

        var page1 = await ListAsync($"?q={Uri.EscapeDataString(marker)}&pageSize=2&page=1");
        var page2 = await ListAsync($"?q={Uri.EscapeDataString(marker)}&pageSize=2&page=2");

        Assert.True(page1.Total >= 3);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page2.Items.Count >= 1);
        Assert.All(page1.Items.Concat(page2.Items), r => Assert.Contains($"Paged {marker}", r.Title));
    }
}
