using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;

namespace PersonalHealthRecords.Api.Features.Records;

public static class RecordsEndpoints
{
    public static IEndpointRouteBuilder MapRecordsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/records")
            .WithTags("Records")
            .RequireAuthorization();

        group.MapGet("/", ListAsync)
            .WithSummary("List records (timeline), newest first, with filtering, search and pagination.");

        group.MapGet("/{id:guid}", GetByIdAsync)
            .WithSummary("Get a single record by id, including soft-deleted records.");

        group.MapPost("/", CreateAsync)
            .WithSummary("Create a medical record.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithSummary("Update a medical record.");

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithSummary("Soft-delete a record (moves it to trash).");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .WithSummary("Restore a soft-deleted record.");

        group.MapPost("/{id:guid}/purge", PurgeAsync)
            .WithSummary("Permanently delete a record from trash. Only works on already soft-deleted records.");

        group.MapGet("/{id:guid}/audit-events", GetAuditEventsAsync)
            .WithSummary("Audit history for a record.");

        return app;
    }

    private static async Task<Ok<PagedResult<RecordDto>>> ListAsync(
        AppDbContext db, [AsParameters] RecordListQuery query, CancellationToken ct)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<MedicalRecord> records = db.MedicalRecords;
        if (query.Status != RecordStatus.Active)
        {
            records = records.IgnoreQueryFilters();
            if (query.Status == RecordStatus.Deleted)
            {
                records = records.Where(r => r.DeletedAt != null);
            }
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            records = records.Where(r =>
                EF.Functions.ILike(r.Title, $"%{term}%") ||
                (r.Summary != null && EF.Functions.ILike(r.Summary, $"%{term}%")) ||
                (r.Provider != null && EF.Functions.ILike(r.Provider, $"%{term}%")) ||
                (r.Facility != null && EF.Functions.ILike(r.Facility, $"%{term}%")) ||
                r.Tags.Any(t => EF.Functions.ILike(t.Name, $"%{term}%")));
        }

        if (query.Type is { } type)
        {
            records = records.Where(r => r.RecordType == type);
        }

        if (query.Tag is { } tagId)
        {
            records = records.Where(r => r.Tags.Any(t => t.Id == tagId));
        }

        if (!string.IsNullOrWhiteSpace(query.Provider))
        {
            records = records.Where(r => r.Provider != null && EF.Functions.ILike(r.Provider, $"%{query.Provider.Trim()}%"));
        }

        if (!string.IsNullOrWhiteSpace(query.Facility))
        {
            records = records.Where(r => r.Facility != null && EF.Functions.ILike(r.Facility, $"%{query.Facility.Trim()}%"));
        }

        if (query.From is { } from)
        {
            records = records.Where(r => r.OccurredAt >= from.ToUniversalTime());
        }

        if (query.To is { } to)
        {
            records = records.Where(r => r.OccurredAt <= to.ToUniversalTime());
        }

        var total = await records.CountAsync(ct);
        var items = await records
            .OrderByDescending(r => r.OccurredAt)
            .ThenByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(r => r.Tags)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<RecordDto>(
            [.. items.Select(RecordMapper.ToDto)], total, page, pageSize));
    }

    private static async Task<Results<Ok<RecordDto>, NotFound>> GetByIdAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var record = await db.MedicalRecords
            .IgnoreQueryFilters()
            .Include(r => r.Tags)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        return record is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(RecordMapper.ToDto(record));
    }

    private static async Task<Results<Created<RecordDto>, ValidationProblem>> CreateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, CreateRecordRequest request, CancellationToken ct)
    {
        var occurredAt = request.OccurredAt.ToUniversalTime();
        var recordedAt = request.RecordedAt?.ToUniversalTime();
        var errors = RecordValidator.Validate(
            request.Title, occurredAt, recordedAt,
            request.Provider, request.Facility, request.Summary, request.Tags);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var now = DateTimeOffset.UtcNow;
        var actor = user.Identity?.Name;
        var record = new MedicalRecord
        {
            RecordType = request.RecordType,
            Title = request.Title.Trim(),
            OccurredAt = occurredAt,
            RecordedAt = recordedAt,
            Provider = request.Provider?.Trim(),
            Facility = request.Facility?.Trim(),
            Summary = request.Summary?.Trim(),
            Source = request.Source,
            CreatedAt = now,
            CreatedBy = actor,
        };
        record.Tags = await TagResolver.ResolveAsync(db, request.Tags, ct);

        db.MedicalRecords.Add(record);
        audit.Add(AuditLog.Created, AuditLog.EntityType, record.Id, actor, new { title = record.Title });
        await db.SaveChangesAsync(ct);

        return TypedResults.Created($"/api/records/{record.Id}", RecordMapper.ToDto(record));
    }

    private static async Task<Results<Ok<RecordDto>, NotFound, ValidationProblem>> UpdateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, UpdateRecordRequest request, CancellationToken ct)
    {
        var occurredAt = request.OccurredAt.ToUniversalTime();
        var recordedAt = request.RecordedAt?.ToUniversalTime();
        var errors = RecordValidator.Validate(
            request.Title, occurredAt, recordedAt,
            request.Provider, request.Facility, request.Summary, request.Tags);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var record = await db.MedicalRecords
            .IgnoreQueryFilters()
            .Include(r => r.Tags)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (record is null)
        {
            return TypedResults.NotFound();
        }

        var changes = CollectChanges(record, request);

        record.RecordType = request.RecordType;
        record.Title = request.Title.Trim();
        record.OccurredAt = occurredAt;
        record.RecordedAt = recordedAt;
        record.Provider = request.Provider?.Trim();
        record.Facility = request.Facility?.Trim();
        record.Summary = request.Summary?.Trim();
        record.Source = request.Source;
        record.Tags = await TagResolver.ResolveAsync(db, request.Tags, ct);
        record.UpdatedAt = DateTimeOffset.UtcNow;
        record.UpdatedBy = user.Identity?.Name;

        if (changes.Count > 0)
        {
            audit.Add(AuditLog.Updated, AuditLog.EntityType, record.Id, record.UpdatedBy, new { changed = changes });
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(RecordMapper.ToDto(record));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var record = await db.MedicalRecords
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (record is null)
        {
            return TypedResults.NotFound();
        }

        if (record.DeletedAt is null)
        {
            record.DeletedAt = DateTimeOffset.UtcNow;
            record.DeletedBy = user.Identity?.Name;
            audit.Add(AuditLog.Deleted, AuditLog.EntityType, record.Id, record.DeletedBy);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<RecordDto>, NotFound>> RestoreAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var record = await db.MedicalRecords
            .IgnoreQueryFilters()
            .Include(r => r.Tags)
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (record is null)
        {
            return TypedResults.NotFound();
        }

        if (record.DeletedAt is not null)
        {
            record.DeletedAt = null;
            record.DeletedBy = null;
            audit.Add(AuditLog.Restored, AuditLog.EntityType, record.Id, user.Identity?.Name);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(RecordMapper.ToDto(record));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> PurgeAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var record = await db.MedicalRecords
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == id, ct);
        if (record is null)
        {
            return TypedResults.NotFound();
        }

        if (record.DeletedAt is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Record is not deleted.",
                detail: "Move the record to trash before purging it.");
        }

        audit.Add(AuditLog.Purged, AuditLog.EntityType, record.Id, user.Identity?.Name, new { title = record.Title });
        db.MedicalRecords.Remove(record);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<IReadOnlyList<AuditEventDto>>, NotFound>> GetAuditEventsAsync(
        AppDbContext db, Guid id, CancellationToken ct)
    {
        var exists = await db.MedicalRecords.IgnoreQueryFilters().AnyAsync(r => r.Id == id, ct);
        if (!exists)
        {
            return TypedResults.NotFound();
        }

        var events = await db.AuditEvents
            .Where(a => a.EntityType == AuditLog.EntityType && a.EntityId == id)
            .OrderBy(a => a.At)
            .ToListAsync(ct);

        return TypedResults.Ok<IReadOnlyList<AuditEventDto>>([.. events.Select(AuditEventDto.From)]);
    }

    private static List<string> CollectChanges(MedicalRecord record, UpdateRecordRequest request)
    {
        var changes = new List<string>();
        if (record.RecordType != request.RecordType) changes.Add("recordType");
        if (record.Title != request.Title.Trim()) changes.Add("title");
        if (record.OccurredAt != request.OccurredAt) changes.Add("occurredAt");
        if (record.RecordedAt != request.RecordedAt) changes.Add("recordedAt");
        if (record.Provider != request.Provider?.Trim()) changes.Add("provider");
        if (record.Facility != request.Facility?.Trim()) changes.Add("facility");
        if (record.Summary != request.Summary?.Trim()) changes.Add("summary");
        if (record.Source != request.Source) changes.Add("source");
        if (!TagNamesEqual(TagResolver.TagNames(record), request.Tags)) changes.Add("tags");
        return changes;
    }

    private static bool TagNamesEqual(List<string> current, IReadOnlyList<string>? requested)
    {
        var requestedNames = (requested ?? [])
            .Select(n => n.Trim())
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return current.SequenceEqual(requestedNames, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed record AuditEventDto(Guid Id, string Action, string? Actor, DateTimeOffset At, object? Details)
{
    public static AuditEventDto From(AuditEvent e) => new(
        e.Id, e.Action, e.Actor, e.At,
        e.Details is null ? null : System.Text.Json.Nodes.JsonNode.Parse(e.Details));
}
