using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Tests.Infrastructure;

namespace PersonalHealthRecords.Api.Tests;

[Collection("api")]
public sealed class ValidationTests(ApiTestFixture fixture)
{
    private static DateTimeOffset At(int year, int month, int day) =>
        new(new DateTime(year, month, day, 10, 0, 0, DateTimeKind.Local));

    private static CreateRecordRequest ValidRequest() => new(
        RecordType.Other,
        "Valid title",
        At(2026, 1, 1),
        RecordedAt: null,
        Provider: null,
        Facility: null,
        Summary: null,
        Source: RecordSource.SelfEntered,
        Tags: null);

    private async Task<JsonDocument> PostInvalidAsync(CreateRecordRequest request)
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/records", request, Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString());
        var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(problem);
        Assert.True(problem!.RootElement.TryGetProperty("traceId", out _), "problem details must include traceId");
        return problem;
    }

    [Fact]
    public async Task Empty_title_is_rejected()
    {
        var problem = await PostInvalidAsync(ValidRequest() with { Title = "   " });
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("title", out _));
    }

    [Fact]
    public async Task Missing_title_is_rejected()
    {
        var problem = await PostInvalidAsync(ValidRequest() with { Title = "" });
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("title", out _));
    }

    [Fact]
    public async Task Future_occurred_at_is_rejected()
    {
        var problem = await PostInvalidAsync(ValidRequest() with { OccurredAt = DateTimeOffset.UtcNow.AddDays(5) });
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("occurredAt", out _));
    }

    [Fact]
    public async Task Too_many_tags_are_rejected()
    {
        var problem = await PostInvalidAsync(ValidRequest() with
        {
            Tags = Enumerable.Range(1, 21).Select(i => $"tag-{i}").ToArray(),
        });
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("tags", out _));
    }

    [Fact]
    public async Task Oversized_tag_is_rejected()
    {
        var problem = await PostInvalidAsync(ValidRequest() with { Tags = [new string('x', 51)] });
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("tags", out _));
    }

    [Fact]
    public async Task Oversized_summary_is_rejected()
    {
        var problem = await PostInvalidAsync(ValidRequest() with { Summary = new string('x', 10_001) });
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("summary", out _));
    }

    [Fact]
    public async Task Valid_request_passes_validation()
    {
        var response = await fixture.Client.PostAsJsonAsync("/api/records", ValidRequest(), Json.Options);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
