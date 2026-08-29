using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Features.Records;

public enum RecordStatus
{
    Active,
    Deleted,
    All,
}

public sealed record RecordDto(
    Guid Id,
    RecordType RecordType,
    string Title,
    DateTimeOffset OccurredAt,
    DateTimeOffset? RecordedAt,
    string? Provider,
    string? Facility,
    string? Summary,
    RecordSource Source,
    IReadOnlyList<string> Tags,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? DeletedAt,
    string? DeletedBy);

public sealed record CreateRecordRequest(
    [property: Description("Kind of medical record, e.g. Encounter, LabResult, Medication.")] RecordType RecordType,
    string Title,
    DateTimeOffset OccurredAt,
    DateTimeOffset? RecordedAt,
    string? Provider,
    string? Facility,
    string? Summary,
    RecordSource Source,
    IReadOnlyList<string>? Tags);

public sealed record UpdateRecordRequest(
    RecordType RecordType,
    string Title,
    DateTimeOffset OccurredAt,
    DateTimeOffset? RecordedAt,
    string? Provider,
    string? Facility,
    string? Summary,
    RecordSource Source,
    IReadOnlyList<string>? Tags);

[Description("Query parameters for the timeline / record list.")]
public sealed record RecordListQuery(
    [property: Description("Free-text search across title, summary, provider, facility and tags.")]
    [FromQuery(Name = "q")]
    string? Q,
    [FromQuery(Name = "type")] RecordType? Type,
    [property: Description("Tag id to filter by.")]
    [FromQuery(Name = "tag")]
    Guid? Tag,
    [FromQuery(Name = "provider")] string? Provider,
    [FromQuery(Name = "facility")] string? Facility,
    [FromQuery(Name = "from")] DateTimeOffset? From,
    [FromQuery(Name = "to")] DateTimeOffset? To,
    [FromQuery(Name = "status")] RecordStatus Status = RecordStatus.Active,
    [FromQuery(Name = "page")] int Page = 1,
    [property: Description("Page size, 1-100.")]
    [FromQuery(Name = "pageSize")]
    int PageSize = 20);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record TagDto(Guid Id, string Name, int RecordCount);

internal static class RecordMapper
{
    public static RecordDto ToDto(MedicalRecord r) => new(
        r.Id,
        r.RecordType,
        r.Title,
        r.OccurredAt,
        r.RecordedAt,
        r.Provider,
        r.Facility,
        r.Summary,
        r.Source,
        [.. r.Tags.Select(t => t.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)],
        r.CreatedAt,
        r.CreatedBy,
        r.UpdatedAt,
        r.UpdatedBy,
        r.DeletedAt,
        r.DeletedBy);
}
