using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Documents;
using PersonalHealthRecords.Api.Features.HealthData;
using PersonalHealthRecords.Api.Features.Records;

namespace PersonalHealthRecords.Api.Features.Ai;

public sealed record ExtractionRunDto(
    Guid Id,
    Guid DocumentId,
    string DocumentFileName,
    string PromptKey,
    string PromptVersion,
    string Model,
    ExtractionRunStatus Status,
    string? ErrorMessage,
    string? RawResponse,
    int CandidateCount,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? CompletedAt);

public sealed record ExtractionCandidateDto(
    Guid Id,
    Guid RunId,
    string EntryType,
    object? Payload,
    string DisplayName,
    ReviewStatus Status,
    Guid? ConfirmedEntryId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt,
    string? ReviewedBy);

/// <summary>Corrected fields supplied by the user during review. Replaces the extracted payload.</summary>
public sealed record CorrectCandidateRequest(JsonElement Fields);

public static class ExtractionEndpoints
{
    public static IEndpointRouteBuilder MapExtractionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/documents/{documentId:guid}/extract", ExtractAsync)
            .WithTags("AI Extraction")
            .RequireAuthorization()
            .WithSummary("Run AI extraction over a document; results land in the review queue.");

        var runs = app.MapGroup("/api/extraction-runs")
            .WithTags("AI Extraction")
            .RequireAuthorization();
        runs.MapGet("/", ListRunsAsync).WithSummary("List extraction runs, newest first.");
        runs.MapGet("/{id:guid}", GetRunAsync).WithSummary("Get one extraction run with its candidates.");

        var candidates = app.MapGroup("/api/extraction-candidates")
            .WithTags("AI Extraction")
            .RequireAuthorization();
        candidates.MapGet("/", ListCandidatesAsync).WithSummary("Review queue: list candidates by status.");
        candidates.MapPost("/{id:guid}/confirm", ConfirmAsync).WithSummary("Confirm a candidate; creates the real entry with document provenance.");
        candidates.MapPost("/{id:guid}/correct", CorrectAsync).WithSummary("Confirm a candidate with corrected fields.");
        candidates.MapPost("/{id:guid}/reject", RejectAsync).WithSummary("Reject a candidate.");

        return app;
    }

    private static async Task<Results<Ok<ExtractionRunDto>, NotFound, ProblemHttpResult>> ExtractAsync(
        AppDbContext db, ExtractionService extraction, IAiClient ai, IAuditService audit,
        ClaimsPrincipal user, Guid documentId, CancellationToken ct)
    {
        if (!ai.Options.IsEnabled)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "AI is not configured.",
                detail: "Set Ai__BaseUrl and Ai__ApiKey to enable extraction.");
        }

        if (!await db.Documents.AnyAsync(d => d.Id == documentId, ct))
        {
            return TypedResults.NotFound();
        }

        var run = await extraction.ExtractAsync(documentId, user.Identity?.Name, ct);
        audit.Add("extraction.run", "ExtractionRun", run.Id, user.Identity?.Name,
            new { documentId, status = run.Status.ToString(), candidates = run.Candidates.Count });

        var fileName = await db.Documents.Where(d => d.Id == documentId).Select(d => d.OriginalFileName).FirstAsync(ct);
        return TypedResults.Ok(ToRunDto(run, fileName));
    }

    private static async Task<Ok<PagedResult<ExtractionRunDto>>> ListRunsAsync(
        AppDbContext db, CancellationToken ct)
    {
        var runs = await db.ExtractionRuns
            .OrderByDescending(r => r.CreatedAt)
            .Take(100)
            .Include(r => r.Document)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<ExtractionRunDto>(
            [.. runs.Select(r => ToRunDto(r, r.Document?.OriginalFileName))],
            runs.Count, 1, 100));
    }

    private static async Task<Results<Ok<ExtractionRunDto>, NotFound>> GetRunAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var run = await db.ExtractionRuns
            .Include(r => r.Document)
            .Include(r => r.Candidates)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        return run is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ToRunDto(run, run.Document?.OriginalFileName));
    }

    private static async Task<Ok<PagedResult<ExtractionCandidateDto>>> ListCandidatesAsync(
        AppDbContext db, [FromQuery(Name = "status")] ReviewStatus? status, CancellationToken ct)
    {
        var query = db.ExtractionCandidates.AsNoTracking();
        if (status is { } s)
        {
            query = query.Where(c => c.Status == s);
        }

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<ExtractionCandidateDto>(
            [.. items.Select(ToCandidateDto)], items.Count, 1, 200));
    }

    private static async Task<Results<Ok<ExtractionCandidateDto>, NotFound, ValidationProblem, ProblemHttpResult>> ConfirmAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct) =>
        await ReviewAsync(db, audit, user, id, correctedFields: null, isCorrection: false, ct);

    private static async Task<Results<Ok<ExtractionCandidateDto>, NotFound, ValidationProblem, ProblemHttpResult>> CorrectAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CorrectCandidateRequest request, CancellationToken ct) =>
        await ReviewAsync(db, audit, user, id, request.Fields, isCorrection: true, ct);

    private static async Task<Results<Ok<ExtractionCandidateDto>, NotFound, ValidationProblem, ProblemHttpResult>> RejectAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var candidate = await db.ExtractionCandidates.Include(c => c.Run).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (candidate is null)
        {
            return TypedResults.NotFound();
        }

        if (candidate.Status != ReviewStatus.Pending)
        {
            return AlreadyReviewed();
        }

        candidate.Status = ReviewStatus.Rejected;
        candidate.ReviewedAt = DateTimeOffset.UtcNow;
        candidate.ReviewedBy = user.Identity?.Name;
        audit.Add("extraction.rejected", "ExtractionCandidate", candidate.Id, candidate.ReviewedBy,
            new { entryType = candidate.EntryType, runId = candidate.RunId });
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(ToCandidateDto(candidate));
    }

    private static ProblemHttpResult AlreadyReviewed() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Candidate was already reviewed.");

    /// <summary>
    /// Confirms (or corrects) a candidate: validates the fields, creates the real entity with
    /// the source document attached as provenance, and marks the candidate reviewed.
    /// </summary>
    private static async Task<Results<Ok<ExtractionCandidateDto>, NotFound, ValidationProblem, ProblemHttpResult>> ReviewAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, JsonElement? correctedFields, bool isCorrection, CancellationToken ct)
    {
        var candidate = await db.ExtractionCandidates.Include(c => c.Run).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (candidate is null)
        {
            return TypedResults.NotFound();
        }

        if (candidate.Status != ReviewStatus.Pending)
        {
            return AlreadyReviewed();
        }

        var fields = correctedFields
            ?? JsonDocument.Parse(candidate.Payload).RootElement.Clone();

        var actor = user.Identity?.Name;
        var now = DateTimeOffset.UtcNow;

        switch (candidate.EntryType)
        {
            case "LabResult":
            {
                var observedAt = Fields.Date(fields, "observedAt") ?? now;
                var errors = LabResultsEndpoints.Validate(
                    Fields.Str(fields, "testName"), Fields.Str(fields, "value"),
                    Fields.Str(fields, "unit"), Fields.Str(fields, "referenceRange"),
                    Fields.Str(fields, "notes"), observedAt);
                var flagError = Fields.Enum<AbnormalFlag>(fields, "abnormalFlag", out var flag);
                if (flagError is not null)
                {
                    errors["abnormalFlag"] = [flagError];
                }

                if (errors.Count > 0)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var entry = new LabResult
                {
                    SourceDocumentId = candidate.Run.DocumentId,
                    TestName = Fields.Str(fields, "testName")!.Trim(),
                    Value = Fields.Str(fields, "value")!.Trim(),
                    Unit = Fields.Str(fields, "unit")?.Trim(),
                    ReferenceRange = Fields.Str(fields, "referenceRange")?.Trim(),
                    AbnormalFlag = flag,
                    ObservedAt = observedAt.ToUniversalTime(),
                    Notes = Fields.Str(fields, "notes")?.Trim(),
                    CreatedAt = now,
                    CreatedBy = actor,
                };
                db.LabResults.Add(entry);
                audit.Add("lab_result.created", "LabResult", entry.Id, actor, new { testName = entry.TestName });
                candidate.ConfirmedEntryId = entry.Id;
                break;
            }
            case "Medication":
            {
                var startedAt = Fields.Date(fields, "startedAt");
                var endedAt = Fields.Date(fields, "endedAt");
                var errors = MedicationsEndpoints.Validate(
                    Fields.Str(fields, "name"), Fields.Str(fields, "dose"), Fields.Str(fields, "frequency"),
                    Fields.Str(fields, "route"), Fields.Str(fields, "notes"), startedAt, endedAt);
                if (errors.Count > 0)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var entry = new Medication
                {
                    SourceDocumentId = candidate.Run.DocumentId,
                    Name = Fields.Str(fields, "name")!.Trim(),
                    Dose = Fields.Str(fields, "dose")?.Trim(),
                    Frequency = Fields.Str(fields, "frequency")?.Trim(),
                    Route = Fields.Str(fields, "route")?.Trim(),
                    StartedAt = startedAt?.ToUniversalTime(),
                    EndedAt = endedAt?.ToUniversalTime(),
                    Notes = Fields.Str(fields, "notes")?.Trim(),
                    CreatedAt = now,
                    CreatedBy = actor,
                };
                db.Medications.Add(entry);
                audit.Add("medication.created", "Medication", entry.Id, actor, new { name = entry.Name });
                candidate.ConfirmedEntryId = entry.Id;
                break;
            }
            case "Condition":
            {
                var diagnosedAt = Fields.Date(fields, "diagnosedAt");
                var statusError = Fields.Enum<ConditionStatus>(fields, "status", out var status);
                var errors = ConditionsEndpoints.Validate(Fields.Str(fields, "name"), Fields.Str(fields, "notes"), diagnosedAt);
                if (statusError is not null)
                {
                    errors["status"] = [statusError];
                }

                if (errors.Count > 0)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var entry = new Condition
                {
                    SourceDocumentId = candidate.Run.DocumentId,
                    Name = Fields.Str(fields, "name")!.Trim(),
                    Status = status,
                    DiagnosedAt = diagnosedAt?.ToUniversalTime(),
                    Notes = Fields.Str(fields, "notes")?.Trim(),
                    CreatedAt = now,
                    CreatedBy = actor,
                };
                db.Conditions.Add(entry);
                audit.Add("condition.created", "Condition", entry.Id, actor, new { name = entry.Name });
                candidate.ConfirmedEntryId = entry.Id;
                break;
            }
            case "Allergy":
            {
                var identifiedAt = Fields.Date(fields, "identifiedAt");
                var severityError = Fields.Enum<AllergySeverity>(fields, "severity", out var severity);
                var errors = AllergiesEndpoints.Validate(
                    Fields.Str(fields, "substance"), Fields.Str(fields, "reaction"), Fields.Str(fields, "notes"), identifiedAt);
                if (severityError is not null)
                {
                    errors["severity"] = [severityError];
                }

                if (errors.Count > 0)
                {
                    return TypedResults.ValidationProblem(errors);
                }

                var entry = new Allergy
                {
                    SourceDocumentId = candidate.Run.DocumentId,
                    Substance = Fields.Str(fields, "substance")!.Trim(),
                    Severity = severity,
                    Reaction = Fields.Str(fields, "reaction")?.Trim(),
                    IdentifiedAt = identifiedAt?.ToUniversalTime(),
                    Notes = Fields.Str(fields, "notes")?.Trim(),
                    CreatedAt = now,
                    CreatedBy = actor,
                };
                db.Allergies.Add(entry);
                audit.Add("allergy.created", "Allergy", entry.Id, actor, new { substance = entry.Substance });
                candidate.ConfirmedEntryId = entry.Id;
                break;
            }
            default:
                return TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Unknown candidate type.",
                    detail: $"This candidate has type '{candidate.EntryType}' and cannot be confirmed.");
        }

        candidate.Status = isCorrection ? ReviewStatus.Corrected : ReviewStatus.Confirmed;
        candidate.ReviewedAt = now;
        candidate.ReviewedBy = actor;
        audit.Add(isCorrection ? "extraction.corrected" : "extraction.confirmed",
            "ExtractionCandidate", candidate.Id, actor,
            new { entryType = candidate.EntryType, runId = candidate.RunId, entryId = candidate.ConfirmedEntryId });

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ToCandidateDto(candidate));
    }

    private static ExtractionRunDto ToRunDto(ExtractionRun run, string? documentFileName) => new(
        run.Id,
        run.DocumentId,
        documentFileName ?? "",
        run.PromptKey,
        run.PromptVersion,
        run.Model,
        run.Status,
        run.ErrorMessage,
        run.RawResponse,
        run.Candidates.Count,
        run.CreatedAt,
        run.CreatedBy,
        run.CompletedAt);

    private static ExtractionCandidateDto ToCandidateDto(ExtractionCandidate candidate) => new(
        candidate.Id,
        candidate.RunId,
        candidate.EntryType,
        candidate.Payload is null ? null : JsonNode.Parse(candidate.Payload),
        candidate.DisplayName,
        candidate.Status,
        candidate.ConfirmedEntryId,
        candidate.CreatedAt,
        candidate.ReviewedAt,
        candidate.ReviewedBy);
}

/// <summary>Defensive field readers for AI-produced JSON. Missing fields stay missing; invalid enums are errors.</summary>
file static class Fields
{
    public static string? Str(JsonElement fields, string name) =>
        fields.ValueKind == JsonValueKind.Object
            && fields.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static DateTimeOffset? Date(JsonElement fields, string name)
    {
        var text = Str(fields, name);
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var value)
            ? value
            : null;
    }

    /// <summary>Returns an error message when the field is present but not a valid enum name; null otherwise.</summary>
    public static string? Enum<TEnum>(JsonElement fields, string name, out TEnum value) where TEnum : struct, Enum
    {
        var text = Str(fields, name);
        if (text is null)
        {
            value = default;
            return null;
        }

        if (System.Enum.TryParse<TEnum>(text, ignoreCase: true, out var parsed))
        {
            value = parsed;
            return null;
        }

        value = default;
        return $"'{text}' is not a valid {name}.";
    }
}
