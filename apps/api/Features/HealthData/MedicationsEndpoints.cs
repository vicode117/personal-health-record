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

public sealed record MedicationDto(
    Guid Id,
    Guid? RecordId,
    string? RecordTitle,
    Guid? SourceDocumentId,
    string? SourceDocumentFileName,
    string Name,
    string? Dose,
    string? Frequency,
    string? Route,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    bool IsActive,
    string? Notes,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? DeletedAt);

public sealed record CreateMedicationRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string Name,
    string? Dose,
    string? Frequency,
    string? Route,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    string? Notes);

public sealed record UpdateMedicationRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string Name,
    string? Dose,
    string? Frequency,
    string? Route,
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    string? Notes);

public sealed record MedicationListQuery(
    [FromQuery(Name = "q")] string? Q,
    [property: Description("Only medications without an end date.")]
    [FromQuery(Name = "active")]
    bool? Active,
    [FromQuery(Name = "status")] RecordStatus Status = RecordStatus.Active,
    [FromQuery(Name = "page")] int Page = 1,
    [FromQuery(Name = "pageSize")] int PageSize = 20);

public static class MedicationsEndpoints
{
    public static IEndpointRouteBuilder MapMedicationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/medications")
            .WithTags("Medications")
            .RequireAuthorization();

        group.MapPost("/", CreateAsync).WithSummary("Add a medication.");
        group.MapGet("/", ListAsync).WithSummary("List medications, current ones first.");
        group.MapGet("/{id:guid}", GetByIdAsync).WithSummary("Get a medication, including soft-deleted ones.");
        group.MapPut("/{id:guid}", UpdateAsync).WithSummary("Update a medication.");
        group.MapDelete("/{id:guid}", DeleteAsync).WithSummary("Soft-delete a medication.");
        group.MapPost("/{id:guid}/restore", RestoreAsync).WithSummary("Restore a soft-deleted medication.");
        group.MapPost("/{id:guid}/purge", PurgeAsync).WithSummary("Permanently delete a soft-deleted medication.");

        return app;
    }

    internal static Dictionary<string, string[]> Validate(
        string? name, string? dose, string? frequency, string? route, string? notes,
        DateTimeOffset? startedAt, DateTimeOffset? endedAt)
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

        foreach (var (value, field, max) in new[] { (dose, "dose", 100), (frequency, "frequency", 100), (route, "route", 50), (notes, "notes", 2_000) })
        {
            if (value is not null && value.Length > max)
            {
                errors[field] = [$"{char.ToUpperInvariant(field[0])}{field[1..]} must be at most {max} characters."];
            }
        }

        if (startedAt is { } start && start > DateTimeOffset.UtcNow + TimeSpan.FromDays(1))
        {
            errors["startedAt"] = ["Start date cannot be in the future."];
        }

        if (endedAt is { } end && end > DateTimeOffset.UtcNow + TimeSpan.FromDays(1))
        {
            errors["endedAt"] = ["End date cannot be in the future."];
        }

        if (startedAt is { } s && endedAt is { } e && e < s)
        {
            errors["endedAt"] = ["End date cannot be before the start date."];
        }

        return errors;
    }

    private static MedicationDto ToDto(Medication x) => new(
        x.Id,
        x.RecordId,
        x.Record?.Title,
        x.SourceDocumentId,
        x.SourceDocument?.OriginalFileName,
        x.Name,
        x.Dose,
        x.Frequency,
        x.Route,
        x.StartedAt,
        x.EndedAt,
        x.EndedAt is null,
        x.Notes,
        x.CreatedAt,
        x.CreatedBy,
        x.UpdatedAt,
        x.UpdatedBy,
        x.DeletedAt);

    private static void Apply(Medication x, UpdateMedicationRequest request, DateTimeOffset now)
    {
        x.RecordId = request.RecordId;
        x.SourceDocumentId = request.SourceDocumentId;
        x.Name = request.Name.Trim();
        x.Dose = request.Dose?.Trim();
        x.Frequency = request.Frequency?.Trim();
        x.Route = request.Route?.Trim();
        x.StartedAt = request.StartedAt?.ToUniversalTime();
        x.EndedAt = request.EndedAt?.ToUniversalTime();
        x.Notes = request.Notes?.Trim();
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

    private static async Task<Results<Created<MedicationDto>, ValidationProblem>> CreateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, CreateMedicationRequest request, CancellationToken ct)
    {
        var errors = Validate(
            request.Name, request.Dose, request.Frequency, request.Route, request.Notes,
            request.StartedAt, request.EndedAt);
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
        var entry = new Medication
        {
            Name = request.Name,
            CreatedAt = now,
            CreatedBy = user.Identity?.Name,
        };
        Apply(entry, new UpdateMedicationRequest(
            request.RecordId, request.SourceDocumentId, request.Name, request.Dose, request.Frequency,
            request.Route, request.StartedAt, request.EndedAt, request.Notes), now);

        db.Medications.Add(entry);
        audit.Add("medication.created", "Medication", entry.Id, entry.CreatedBy, new { name = entry.Name });
        await db.SaveChangesAsync(ct);
        await db.Entry(entry).Reference(x => x.Record).LoadAsync(ct);
        await db.Entry(entry).Reference(x => x.SourceDocument).LoadAsync(ct);

        return TypedResults.Created($"/api/medications/{entry.Id}", ToDto(entry));
    }

    private static async Task<Ok<PagedResult<MedicationDto>>> ListAsync(
        AppDbContext db, [AsParameters] MedicationListQuery query, CancellationToken ct)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<Medication> entries = db.Medications;
        if (query.Status != RecordStatus.Active)
        {
            entries = entries.IgnoreQueryFilters();
            if (query.Status == RecordStatus.Deleted)
            {
                entries = entries.Where(x => x.DeletedAt != null);
            }
        }

        if (query.Active == true)
        {
            entries = entries.Where(x => x.EndedAt == null);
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
            .OrderByDescending(x => x.EndedAt == null)
            .ThenByDescending(x => x.StartedAt)
            .ThenByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<MedicationDto>(
            [.. items.Select(ToDto)], total, page, pageSize));
    }

    private static async Task<Results<Ok<MedicationDto>, NotFound>> GetByIdAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var entry = await db.Medications
            .IgnoreQueryFilters()
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        return entry is null ? TypedResults.NotFound() : TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<Ok<MedicationDto>, NotFound, ValidationProblem>> UpdateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, UpdateMedicationRequest request, CancellationToken ct)
    {
        var errors = Validate(
            request.Name, request.Dose, request.Frequency, request.Route, request.Notes,
            request.StartedAt, request.EndedAt);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var entry = await db.Medications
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
        if (entry.Dose != request.Dose?.Trim()) changes.Add("dose");
        if (entry.Frequency != request.Frequency?.Trim()) changes.Add("frequency");
        if (entry.Route != request.Route?.Trim()) changes.Add("route");
        if (entry.StartedAt != request.StartedAt?.ToUniversalTime()) changes.Add("startedAt");
        if (entry.EndedAt != request.EndedAt?.ToUniversalTime()) changes.Add("endedAt");
        if (entry.Notes != request.Notes?.Trim()) changes.Add("notes");

        Apply(entry, request, DateTimeOffset.UtcNow);
        if (changes.Count > 0)
        {
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            entry.UpdatedBy = user.Identity?.Name;
            audit.Add("medication.updated", "Medication", entry.Id, entry.UpdatedBy, new { changed = changes });
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Medications.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            entry.DeletedAt = DateTimeOffset.UtcNow;
            entry.DeletedBy = user.Identity?.Name;
            audit.Add("medication.deleted", "Medication", entry.Id, entry.DeletedBy);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MedicationDto>, NotFound>> RestoreAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Medications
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
            audit.Add("medication.restored", "Medication", entry.Id, user.Identity?.Name);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> PurgeAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Medications.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Medication is not deleted.",
                detail: "Move it to trash before purging.");
        }

        audit.Add("medication.purged", "Medication", entry.Id, user.Identity?.Name, new { name = entry.Name });
        db.Medications.Remove(entry);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }
}
