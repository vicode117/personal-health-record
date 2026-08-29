using System.ComponentModel;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Records;

namespace PersonalHealthRecords.Api.Features.HealthData;

public sealed record LabResultDto(
    Guid Id,
    Guid? RecordId,
    string? RecordTitle,
    Guid? SourceDocumentId,
    string? SourceDocumentFileName,
    string TestName,
    string Value,
    string? Unit,
    string? ReferenceRange,
    AbnormalFlag AbnormalFlag,
    DateTimeOffset ObservedAt,
    string? Notes,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? DeletedAt);

public sealed record CreateLabResultRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string TestName,
    string Value,
    string? Unit,
    string? ReferenceRange,
    AbnormalFlag AbnormalFlag,
    DateTimeOffset ObservedAt,
    string? Notes);

public sealed record UpdateLabResultRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string TestName,
    string Value,
    string? Unit,
    string? ReferenceRange,
    AbnormalFlag AbnormalFlag,
    DateTimeOffset ObservedAt,
    string? Notes);

[Description("Query parameters for the lab result list.")]
public sealed record LabResultListQuery(
    [property: Description("Free-text search across test name and notes.")]
    [FromQuery(Name = "q")]
    string? Q,
    [FromQuery(Name = "from")] DateTimeOffset? From,
    [FromQuery(Name = "to")] DateTimeOffset? To,
    [FromQuery(Name = "status")] RecordStatus Status = RecordStatus.Active,
    [FromQuery(Name = "page")] int Page = 1,
    [FromQuery(Name = "pageSize")] int PageSize = 20);

/// <summary>
/// The abnormal flag is only what the source report states. The application never computes
/// it from hard-coded thresholds (spec §16); a NotReported flag stays NotReported.
/// </summary>
public static class LabResultsEndpoints
{
    private const int MaxNotes = 2_000;

    public static IEndpointRouteBuilder MapLabResultEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/lab-results")
            .WithTags("Lab Results")
            .RequireAuthorization();

        group.MapPost("/", CreateAsync).WithSummary("Add a lab result with its original value, unit and reference range.");
        group.MapGet("/", ListAsync).WithSummary("List lab results, newest first.");
        group.MapGet("/{id:guid}", GetByIdAsync).WithSummary("Get a lab result, including soft-deleted ones.");
        group.MapPut("/{id:guid}", UpdateAsync).WithSummary("Update a lab result.");
        group.MapDelete("/{id:guid}", DeleteAsync).WithSummary("Soft-delete a lab result.");
        group.MapPost("/{id:guid}/restore", RestoreAsync).WithSummary("Restore a soft-deleted lab result.");
        group.MapPost("/{id:guid}/purge", PurgeAsync).WithSummary("Permanently delete a soft-deleted lab result.");

        return app;
    }

    internal static Dictionary<string, string[]> Validate(
        string? testName,
        string? value,
        string? unit,
        string? referenceRange,
        string? notes,
        DateTimeOffset observedAt)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(testName))
        {
            errors["testName"] = ["Test name is required."];
        }
        else if (testName.Trim().Length > 200)
        {
            errors["testName"] = ["Test name must be at most 200 characters."];
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            errors["value"] = ["Value is required."];
        }
        else if (value.Trim().Length > 100)
        {
            errors["value"] = ["Value must be at most 100 characters."];
        }

        if (unit is { Length: > 50 })
        {
            errors["unit"] = ["Unit must be at most 50 characters."];
        }

        if (referenceRange is { Length: > 200 })
        {
            errors["referenceRange"] = ["Reference range must be at most 200 characters."];
        }

        if (notes is { Length: > MaxNotes })
        {
            errors["notes"] = [$"Notes must be at most {MaxNotes} characters."];
        }

        if (observedAt > DateTimeOffset.UtcNow + TimeSpan.FromDays(1))
        {
            errors["observedAt"] = ["Observed date cannot be in the future."];
        }

        return errors;
    }

    private static async Task<bool> ReferencesExistAsync(AppDbContext db, Guid? recordId, Guid? documentId, CancellationToken ct)
    {
        if (recordId is { } record && !await db.MedicalRecords.AnyAsync(r => r.Id == record, ct))
        {
            return false;
        }

        if (documentId is { } document && !await db.Documents.AnyAsync(d => d.Id == document, ct))
        {
            return false;
        }

        return true;
    }

    private static async Task<Results<Created<LabResultDto>, ValidationProblem>> CreateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, CreateLabResultRequest request, CancellationToken ct)
    {
        var observedAt = request.ObservedAt.ToUniversalTime();
        var errors = Validate(
            request.TestName, request.Value, request.Unit, request.ReferenceRange, request.Notes, observedAt);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (!await ReferencesExistAsync(db, request.RecordId, request.SourceDocumentId, ct))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["recordId"] = ["Referenced record or document does not exist."],
            });
        }

        var now = DateTimeOffset.UtcNow;
        var actor = user.Identity?.Name;
        var entry = new LabResult
        {
            RecordId = request.RecordId,
            SourceDocumentId = request.SourceDocumentId,
            TestName = request.TestName.Trim(),
            Value = request.Value.Trim(),
            Unit = request.Unit?.Trim(),
            ReferenceRange = request.ReferenceRange?.Trim(),
            AbnormalFlag = request.AbnormalFlag,
            ObservedAt = observedAt,
            Notes = request.Notes?.Trim(),
            CreatedAt = now,
            CreatedBy = actor,
        };

        db.LabResults.Add(entry);
        audit.Add("lab_result.created", "LabResult", entry.Id, actor, new { testName = entry.TestName });
        await db.SaveChangesAsync(ct);
        await db.Entry(entry).Reference(x => x.Record).LoadAsync(ct);
        await db.Entry(entry).Reference(x => x.SourceDocument).LoadAsync(ct);

        return TypedResults.Created($"/api/lab-results/{entry.Id}", LabResultMapper.ToDto(entry));
    }

    private static async Task<Ok<PagedResult<LabResultDto>>> ListAsync(
        AppDbContext db, [AsParameters] LabResultListQuery query, CancellationToken ct)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<LabResult> entries = db.LabResults;
        if (query.Status != RecordStatus.Active)
        {
            entries = entries.IgnoreQueryFilters();
            if (query.Status == RecordStatus.Deleted)
            {
                entries = entries.Where(x => x.DeletedAt != null);
            }
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            entries = entries.Where(x =>
                EF.Functions.ILike(x.TestName, $"%{term}%") ||
                (x.Notes != null && EF.Functions.ILike(x.Notes, $"%{term}%")));
        }

        if (query.From is { } from)
        {
            entries = entries.Where(x => x.ObservedAt >= from.ToUniversalTime());
        }

        if (query.To is { } to)
        {
            entries = entries.Where(x => x.ObservedAt <= to.ToUniversalTime());
        }

        var total = await entries.CountAsync(ct);
        var items = await entries
            .OrderByDescending(x => x.ObservedAt)
            .ThenByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<LabResultDto>(
            [.. items.Select(LabResultMapper.ToDto)], total, page, pageSize));
    }

    private static async Task<Results<Ok<LabResultDto>, NotFound>> GetByIdAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var entry = await db.LabResults
            .IgnoreQueryFilters()
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        return entry is null ? TypedResults.NotFound() : TypedResults.Ok(LabResultMapper.ToDto(entry));
    }

    private static async Task<Results<Ok<LabResultDto>, NotFound, ValidationProblem>> UpdateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, UpdateLabResultRequest request, CancellationToken ct)
    {
        var observedAt = request.ObservedAt.ToUniversalTime();
        var errors = Validate(
            request.TestName, request.Value, request.Unit, request.ReferenceRange, request.Notes, observedAt);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var entry = await db.LabResults
            .IgnoreQueryFilters()
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (!await ReferencesExistAsync(db, request.RecordId, request.SourceDocumentId, ct))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["recordId"] = ["Referenced record or document does not exist."],
            });
        }

        var changes = HealthDataChanges.Collect(entry, request);
        entry.RecordId = request.RecordId;
        entry.SourceDocumentId = request.SourceDocumentId;
        entry.TestName = request.TestName.Trim();
        entry.Value = request.Value.Trim();
        entry.Unit = request.Unit?.Trim();
        entry.ReferenceRange = request.ReferenceRange?.Trim();
        entry.AbnormalFlag = request.AbnormalFlag;
        entry.ObservedAt = observedAt;
        entry.Notes = request.Notes?.Trim();

        if (changes.Count > 0)
        {
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            entry.UpdatedBy = user.Identity?.Name;
            audit.Add("lab_result.updated", "LabResult", entry.Id, entry.UpdatedBy, new { changed = changes });
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(LabResultMapper.ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.LabResults.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            entry.DeletedAt = DateTimeOffset.UtcNow;
            entry.DeletedBy = user.Identity?.Name;
            audit.Add("lab_result.deleted", "LabResult", entry.Id, entry.DeletedBy);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<LabResultDto>, NotFound>> RestoreAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.LabResults
            .IgnoreQueryFilters()
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is not null)
        {
            entry.DeletedAt = null;
            entry.DeletedBy = null;
            audit.Add("lab_result.restored", "LabResult", entry.Id, user.Identity?.Name);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(LabResultMapper.ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> PurgeAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.LabResults.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Lab result is not deleted.",
                detail: "Move it to trash before purging.");
        }

        audit.Add("lab_result.purged", "LabResult", entry.Id, user.Identity?.Name, new { testName = entry.TestName });
        db.LabResults.Remove(entry);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }
}

internal static class LabResultMapper
{
    public static LabResultDto ToDto(LabResult x) => new(
        x.Id,
        x.RecordId,
        x.Record?.Title,
        x.SourceDocumentId,
        x.SourceDocument?.OriginalFileName,
        x.TestName,
        x.Value,
        x.Unit,
        x.ReferenceRange,
        x.AbnormalFlag,
        x.ObservedAt,
        x.Notes,
        x.CreatedAt,
        x.CreatedBy,
        x.UpdatedAt,
        x.UpdatedBy,
        x.DeletedAt);
}

/// <summary>Change tracking shared by the structured health data slices.</summary>
internal static class HealthDataChanges
{
    public static List<string> Collect(LabResult current, UpdateLabResultRequest request)
    {
        var changes = new List<string>();
        if (current.RecordId != request.RecordId) changes.Add("recordId");
        if (current.SourceDocumentId != request.SourceDocumentId) changes.Add("sourceDocumentId");
        if (current.TestName != request.TestName.Trim()) changes.Add("testName");
        if (current.Value != request.Value.Trim()) changes.Add("value");
        if (current.Unit != request.Unit?.Trim()) changes.Add("unit");
        if (current.ReferenceRange != request.ReferenceRange?.Trim()) changes.Add("referenceRange");
        if (current.AbnormalFlag != request.AbnormalFlag) changes.Add("abnormalFlag");
        if (current.ObservedAt != request.ObservedAt.ToUniversalTime()) changes.Add("observedAt");
        if (current.Notes != request.Notes?.Trim()) changes.Add("notes");
        return changes;
    }
}
