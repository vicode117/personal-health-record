using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Records;

namespace PersonalHealthRecords.Api.Features.HealthData;

public sealed record AllergyDto(
    Guid Id,
    Guid? RecordId,
    string? RecordTitle,
    Guid? SourceDocumentId,
    string? SourceDocumentFileName,
    string Substance,
    AllergySeverity Severity,
    string? Reaction,
    DateTimeOffset? IdentifiedAt,
    string? Notes,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? DeletedAt);

public sealed record CreateAllergyRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string Substance,
    AllergySeverity Severity,
    string? Reaction,
    DateTimeOffset? IdentifiedAt,
    string? Notes);

public sealed record UpdateAllergyRequest(
    Guid? RecordId,
    Guid? SourceDocumentId,
    string Substance,
    AllergySeverity Severity,
    string? Reaction,
    DateTimeOffset? IdentifiedAt,
    string? Notes);

public sealed record AllergyListQuery(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "status")] RecordStatus Status = RecordStatus.Active,
    [FromQuery(Name = "page")] int Page = 1,
    [FromQuery(Name = "pageSize")] int PageSize = 20);

public static class AllergiesEndpoints
{
    public static IEndpointRouteBuilder MapAllergyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/allergies")
            .WithTags("Allergies")
            .RequireAuthorization();

        group.MapPost("/", CreateAsync).WithSummary("Add an allergy.");
        group.MapGet("/", ListAsync).WithSummary("List allergies, severe first.");
        group.MapGet("/{id:guid}", GetByIdAsync).WithSummary("Get an allergy, including soft-deleted ones.");
        group.MapPut("/{id:guid}", UpdateAsync).WithSummary("Update an allergy.");
        group.MapDelete("/{id:guid}", DeleteAsync).WithSummary("Soft-delete an allergy.");
        group.MapPost("/{id:guid}/restore", RestoreAsync).WithSummary("Restore a soft-deleted allergy.");
        group.MapPost("/{id:guid}/purge", PurgeAsync).WithSummary("Permanently delete a soft-deleted allergy.");

        return app;
    }

    internal static Dictionary<string, string[]> Validate(
        string? substance, string? reaction, string? notes, DateTimeOffset? identifiedAt)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(substance))
        {
            errors["substance"] = ["Substance is required."];
        }
        else if (substance.Trim().Length > 200)
        {
            errors["substance"] = ["Substance must be at most 200 characters."];
        }

        if (reaction is { Length: > 500 })
        {
            errors["reaction"] = ["Reaction must be at most 500 characters."];
        }

        if (notes is { Length: > 2_000 })
        {
            errors["notes"] = ["Notes must be at most 2,000 characters."];
        }

        if (identifiedAt is { } at && at > DateTimeOffset.UtcNow + TimeSpan.FromDays(1))
        {
            errors["identifiedAt"] = ["Identified date cannot be in the future."];
        }

        return errors;
    }

    private static AllergyDto ToDto(Allergy x) => new(
        x.Id,
        x.RecordId,
        x.Record?.Title,
        x.SourceDocumentId,
        x.SourceDocument?.OriginalFileName,
        x.Substance,
        x.Severity,
        x.Reaction,
        x.IdentifiedAt,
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

    private static async Task<Results<Created<AllergyDto>, ValidationProblem>> CreateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, CreateAllergyRequest request, CancellationToken ct)
    {
        var errors = Validate(request.Substance, request.Reaction, request.Notes, request.IdentifiedAt);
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
        var entry = new Allergy
        {
            RecordId = request.RecordId,
            SourceDocumentId = request.SourceDocumentId,
            Substance = request.Substance.Trim(),
            Severity = request.Severity,
            Reaction = request.Reaction?.Trim(),
            IdentifiedAt = request.IdentifiedAt?.ToUniversalTime(),
            Notes = request.Notes?.Trim(),
            CreatedAt = now,
            CreatedBy = user.Identity?.Name,
        };

        db.Allergies.Add(entry);
        audit.Add("allergy.created", "Allergy", entry.Id, entry.CreatedBy, new { substance = entry.Substance });
        await db.SaveChangesAsync(ct);
        await db.Entry(entry).Reference(x => x.Record).LoadAsync(ct);
        await db.Entry(entry).Reference(x => x.SourceDocument).LoadAsync(ct);

        return TypedResults.Created($"/api/allergies/{entry.Id}", ToDto(entry));
    }

    private static async Task<Ok<PagedResult<AllergyDto>>> ListAsync(
        AppDbContext db, [AsParameters] AllergyListQuery query, CancellationToken ct)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<Allergy> entries = db.Allergies;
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
                EF.Functions.ILike(x.Substance, $"%{term}%") ||
                (x.Reaction != null && EF.Functions.ILike(x.Reaction, $"%{term}%")) ||
                (x.Notes != null && EF.Functions.ILike(x.Notes, $"%{term}%")));
        }

        var total = await entries.CountAsync(ct);
        var items = await entries
            .OrderByDescending(x => x.Severity)
            .ThenBy(x => x.Substance)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<AllergyDto>(
            [.. items.Select(ToDto)], total, page, pageSize));
    }

    private static async Task<Results<Ok<AllergyDto>, NotFound>> GetByIdAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var entry = await db.Allergies
            .IgnoreQueryFilters()
            .Include(x => x.Record)
            .Include(x => x.SourceDocument)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        return entry is null ? TypedResults.NotFound() : TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<Ok<AllergyDto>, NotFound, ValidationProblem>> UpdateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, UpdateAllergyRequest request, CancellationToken ct)
    {
        var errors = Validate(request.Substance, request.Reaction, request.Notes, request.IdentifiedAt);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var entry = await db.Allergies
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
        if (entry.Substance != request.Substance.Trim()) changes.Add("substance");
        if (entry.Severity != request.Severity) changes.Add("severity");
        if (entry.Reaction != request.Reaction?.Trim()) changes.Add("reaction");
        if (entry.IdentifiedAt != request.IdentifiedAt?.ToUniversalTime()) changes.Add("identifiedAt");
        if (entry.Notes != request.Notes?.Trim()) changes.Add("notes");

        entry.RecordId = request.RecordId;
        entry.SourceDocumentId = request.SourceDocumentId;
        entry.Substance = request.Substance.Trim();
        entry.Severity = request.Severity;
        entry.Reaction = request.Reaction?.Trim();
        entry.IdentifiedAt = request.IdentifiedAt?.ToUniversalTime();
        entry.Notes = request.Notes?.Trim();

        if (changes.Count > 0)
        {
            entry.UpdatedAt = DateTimeOffset.UtcNow;
            entry.UpdatedBy = user.Identity?.Name;
            audit.Add("allergy.updated", "Allergy", entry.Id, entry.UpdatedBy, new { changed = changes });
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Allergies.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            entry.DeletedAt = DateTimeOffset.UtcNow;
            entry.DeletedBy = user.Identity?.Name;
            audit.Add("allergy.deleted", "Allergy", entry.Id, entry.DeletedBy);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<AllergyDto>, NotFound>> RestoreAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Allergies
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
            audit.Add("allergy.restored", "Allergy", entry.Id, user.Identity?.Name);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(ToDto(entry));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> PurgeAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var entry = await db.Allergies.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null)
        {
            return TypedResults.NotFound();
        }

        if (entry.DeletedAt is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Allergy is not deleted.",
                detail: "Move it to trash before purging.");
        }

        audit.Add("allergy.purged", "Allergy", entry.Id, user.Identity?.Name, new { substance = entry.Substance });
        db.Allergies.Remove(entry);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }
}
