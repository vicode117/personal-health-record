namespace PersonalHealthRecords.Api.Features.Records;

/// <summary>Server-side validation for record create/update requests.</summary>
public static class RecordValidator
{
    public const int MaxTitleLength = 200;
    public const int MaxSummaryLength = 10_000;
    public const int MaxProviderLength = 200;
    public const int MaxFacilityLength = 200;
    public const int MaxTagLength = 50;
    public const int MaxTagCount = 20;
    private static readonly TimeSpan MaxFutureSkew = TimeSpan.FromDays(1);

    public static Dictionary<string, string[]> Validate(
        string? title,
        DateTimeOffset occurredAt,
        DateTimeOffset? recordedAt,
        string? provider,
        string? facility,
        string? summary,
        IReadOnlyList<string>? tags)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(title))
        {
            errors["title"] = ["Title is required."];
        }
        else if (title.Trim().Length > MaxTitleLength)
        {
            errors["title"] = [$"Title must be at most {MaxTitleLength} characters."];
        }

        if (occurredAt > DateTimeOffset.UtcNow + MaxFutureSkew)
        {
            errors["occurredAt"] = ["Occurred-at date cannot be in the future."];
        }

        if (recordedAt is { } recorded && recorded > DateTimeOffset.UtcNow + MaxFutureSkew)
        {
            errors["recordedAt"] = ["Recorded-at date cannot be in the future."];
        }

        if (provider is { Length: > MaxProviderLength })
        {
            errors["provider"] = [$"Provider must be at most {MaxProviderLength} characters."];
        }

        if (facility is { Length: > MaxFacilityLength })
        {
            errors["facility"] = [$"Facility must be at most {MaxFacilityLength} characters."];
        }

        if (summary is { Length: > MaxSummaryLength })
        {
            errors["summary"] = [$"Summary must be at most {MaxSummaryLength} characters."];
        }

        if (tags is { Count: > MaxTagCount })
        {
            errors["tags"] = [$"At most {MaxTagCount} tags are allowed."];
        }
        else if (tags is { } tagList && tagList.Any(t => t.Trim() is { Length: > MaxTagLength } or { Length: 0 }))
        {
            errors["tags"] = [$"Tags must be between 1 and {MaxTagLength} characters."];
        }

        return errors;
    }
}
