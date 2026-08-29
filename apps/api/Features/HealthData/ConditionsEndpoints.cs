using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Records;

namespace PersonalHealthRecords.Api.Features.HealthData;

public sealed record ConditionDto(
    Guid Id,
    Guid? RecordId,
    string? RecordTitle,
    Guid? SourceDocumentId,
    string? SourceDocumentFileName,
    string Name,
    ConditionStatus Status,
    DateTimeOffset? DiagnosedAt,
    string? Notes,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? DeletedAt);

public sealed record CreateConditionRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string Name,
    ConditionStatus Status,
    DateTimeOffset? DiagnosedAt,
    string? Notes);

public sealed record UpdateConditionRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string Name,
    ConditionStatus Status,
    DateTimeOffset? DiagnosedAt,
    string? Notes);

public sealed record ConditionListQuery(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "conditionStatus")] ConditionStatus? ConditionStatus,
    [FromQuery(Name = "status")] RecordStatus Status = RecordStatus.Active,
    [FromQuery(Name = "page")] int Page = 1,
    [FromQuery(Name = "pageSize")] int PageSize = 20);

public static class ConditionsEndpoints
{
    public static IEndpointRouteBuilder MapConditionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/conditions")
            .WithTags("Conditions")
            .RequireAuthorization();

        group.MapPost("/", CreateAsync).WithSummary("Add a condition.");
        group.MapGet("/", ListAsync).WithSummary("List conditions, active first.");
        group.MapGet("/{id:guid}", GetByIdAsync).WithSummary("Get a condition, including soft-deleted ones.");
        group.MapPut("/{id:guid}", UpdateAsync).WithSummary("Update a condition.");
        group.MapDelete("/{id:guid}", DeleteAsync).WithSummary("Soft-delete a condition.");
        group.MapPost("/{id:guid}/restore", RestoreAsync).WithSummary("Restore a soft-deleted condition.");
        group.MapPost("/{id:guid}/purge", PurgeAsync).WithSummary("Permanently delete a soft-deleted condition.");

        return app;
    }

    internal static Dictionary<string, string[]> Validate(
        string? name, string? notes, DateTimeOffset? diagnosedAt)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(name))
        {
            errors["name"] = ["Name is required."];
        }
        else if (name.Trim().Length > 200)
        {
            errors["name"] = ["Name must be at most 200 characters."];
        }

        if (notes is { Length: > 2_000 })
        {
            errors["notes"] = ["Notes must be at most 2,000 characters."];
        }

        if (diagnosedAt is { } at && at > DateTimeOffset.UtcNow + TimeSpan.FromDays(1))
        {
            errors["diagnosedAt"] = ["Diagnosis date cannot be in the future."];
        }

        return errors;
    }

    private static ConditionDto ToDto(Condition x) => new(
        x.Id,
        x.RecordId,
        x.Record?.Title,
        x.SourceDocumentId,
        x.SourceDocument?.OriginalFileName,
        x.Name,
        x.Status,
        x.DiagnosedAt,
        x.Notes,
        x.CreatedAt,
        x.CreatedBy,
        x.UpdatedAt,
        x.UpdatedBy,
        x.DeletedAt);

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

    private static async Task<Results<Created<ConditionDto>, ValidationProblem>> CreateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, CreateConditionRequest request, CancellationToken ct)
    {
        var errors = Validate(request.Name, request.Notes, request.DiagnosedAt);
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
        var entry = new Condition
        {
            RecordId = request.RecordId,
            SourceDocumentId = request.SourceDocumentId,
            Name = request.Name.Trim(),
            Status = request.Status,
            DiagnosedAt = request.DiagnosedAt?.ToUniversalTime(),
            Notes = request.Notes?.Trim(),
            CreatedAt = now,
            CreatedBy = user.Identity?.Name,
        };

        db.Conditions.Add(entry);
        audit.Add("condition.created", "Condition", entry.Id, entry.CreatedBy, new { name = entry.Name });
        await db.SaveChangesAsync(ct);
        await db.Entry(entry).Reference(x => x.Record).LoadAsync(ct);
        await db.Entry(entry).Reference(x => x.SourceDocument).LoadAsync(ct);

        return TypedResults.Created($"/api/conditions/{entry.Id}", ToDto(entry));
    }

    private static async Task<Ok<PagedResult<ConditionDto>>> ListAsync(
        AppDbContext db, [AsParameters] ConditionListQuery query, CancellationToken ct)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<Condition> entries = db.Conditions;
        if (query.Status != RecordStatus.Active)
        {
            entries = entries.IgnoreQueryFilters();
            if (query.Status == RecordStatus.Deleted)
            {
                entries = entries.Where(x => x.DeletedAt != null);
            }
        }

        if (query.ConditionStatus is { } conditionStatus)
        {
            entries = entries.Where(x => x.Status == conditionStatus);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            entries = entries.Where(x =>
                EF.Functions.ILike(x.Name, $"%{term}%") ||
                (x.Notes != null && EF.Functions.ILike(x.Notes, $"%{term}%")));
        }

        var total = await entries.CountAsync(ct);
        var items = await entries
            .OrderByDescending(x => x.Status == ConditionStatus.Active)
            .ThenBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<ConditionDto>(
            [.. items.Select(ToDto)], total, page, pageSize));
    }

    private static async Task<Results<Ok<ConditionDto>, NotFound>> GetByIdAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var entry = await db.Conditions
            .IgnoreQueryFilters()
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        return entry is null ? TypedResults.NotFound() : TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<Ok<ConditionDto>, NotFound, ValidationProblem>> UpdateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, UpdateConditionRequest request, CancellationToken ct)
    {
        var errors = Validate(request.Name, request.Notes, request.DiagnosedAt);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var entry = await db.Conditions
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

        var changes = new List<string>();
        if (entry.RecordId != request.RecordId) changes.Add("recordId");
        if (entry.SourceDocumentId != request.SourceDocumentId) changes.Add("sourceDocumentId");
        if (entry.Name != request.Name.Trim()) changes.Add("name");
        if (entry.Status != request.Status) changes.Add("status");
        if (entry.DiagnosedAt != request.DiagnosedAt?.ToUniversalTime()) changes.Add("diagnosedAt");
        if (entry.Notes != request.Notes?.Trim()) changes.Add("notes");

        entry.RecordId = request.RecordId;
        entry.SourceDocumentId = request.SourceDocumentId;
        entry.Name = request.Name.Trim();
        entry.Status = request.Status;
        entry.DiagnosedAt = request.DiagnosedAt?.ToUniversalTime();
        entry.Notes = request.Notes?.Trim();

        if (changes.Count > 0)
        {
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            entry.UpdatedBy = user.Identity?.Name;
            audit.Add("condition.updated", "Condition", entry.Id, entry.UpdatedBy, new { changed = changes });
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Conditions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            entry.DeletedAt = DateTimeOffset.UtcNow;
            entry.DeletedBy = user.Identity?.Name;
            audit.Add("condition.deleted", "Condition", entry.Id, entry.DeletedBy);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<ConditionDto>, NotFound>> RestoreAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Conditions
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
            audit.Add("condition.restored", "Condition", entry.Id, user.Identity?.Name);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> PurgeAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Conditions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Condition is not deleted.",
                detail: "Move it to trash before purging.");
        }

        audit.Add("condition.purged", "Condition", entry.Id, user.Identity?.Name, new { name = entry.Name });
        db.Conditions.Remove(entry);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }
}
