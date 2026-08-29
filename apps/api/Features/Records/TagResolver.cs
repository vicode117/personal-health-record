using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;

namespace PersonalHealthRecords.Api.Features.Records;

internal static class TagResolver
{
    /// <summary>
    /// Maps tag names to existing Tag rows (case-insensitive), creating missing ones.
    /// Names are trimmed; empty entries are dropped; more than MaxTagCount entries are ignored.
    /// </summary>
    public static async Task<List<Tag>> ResolveAsync(AppDbContext db, IReadOnlyList<string>? names, CancellationToken ct)
    {
        var cleaned = (names ?? [])
            .Select(n => n.Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(RecordValidator.MaxTagCount)
            .ToList();

        if (cleaned.Count == 0)
        {
            return [];
        }

        var lowerNames = cleaned.Select(n => n.ToLowerInvariant()).ToList();
        var existing = await db.Tags
            .Where(t => lowerNames.Contains(t.Name.ToLower()))
            .ToDictionaryAsync(t => t.Name.ToLowerInvariant(), ct);

        var result = new List<Tag>(cleaned.Count);
        foreach (var name in cleaned)
        {
            if (!existing.TryGetValue(name.ToLowerInvariant(), out var tag))
            {
                tag = new Tag { Name = name };
                db.Tags.Add(tag);
                existing[name.ToLowerInvariant()] = tag;
            }

            result.Add(tag);
        }

        return result;
    }

    public static List<string> TagNames(MedicalRecord record) =>
        [.. record.Tags.Select(t => t.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)];
}
