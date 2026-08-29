using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Features.Records;

public static class TagsEndpoints
{
    public static IEndpointRouteBuilder MapTagsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tags")
            .WithTags("Tags")
            .RequireAuthorization();

        group.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            // Counts reflect active records only (the join query filter excludes soft-deleted
            // records), so the tag filter dropdown matches what the timeline shows.
            var tags = await db.Tags
                .OrderBy(t => t.Name)
                .Select(t => new { t.Id, t.Name })
                .ToListAsync(ct);
            var counts = await db.Set<RecordTag>()
                .GroupBy(rt => rt.TagId)
                .Select(g => new { TagId = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            var countByTag = counts.ToDictionary(c => c.TagId, c => c.Count);
            List<TagDto> result = [.. tags.Select(t => new TagDto(t.Id, t.Name, countByTag.GetValueOrDefault(t.Id)))];

            return TypedResults.Ok(result);
        }).WithSummary("List all tags with usage counts.");

        return app;
    }
}
