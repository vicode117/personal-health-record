using System.ComponentModel;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Storage;

namespace PersonalHealthRecords.Api.Features.Documents;

public static class DocumentsEndpoints
{
    public static IEndpointRouteBuilder MapDocumentsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/documents")
            .WithTags("Documents")
            .RequireAuthorization();

        group.MapPost("/", UploadAsync)
            .WithSummary("Upload a document (PDF, JPEG, PNG or WebP).")
            .DisableAntiforgery();

        group.MapGet("/", ListAsync)
            .WithSummary("List documents, newest first, with filtering and pagination.");

        group.MapGet("/{id:guid}", GetByIdAsync)
            .WithSummary("Get document metadata, including soft-deleted documents.");

        group.MapGet("/{id:guid}/content", GetContentAsync)
            .WithSummary("Download the original file. Served inline with range support.");

        group.MapPut("/{id:guid}", UpdateAsync)
            .WithSummary("Update document metadata (type, date, source, description). The file itself is immutable.");

        group.MapDelete("/{id:guid}", DeleteAsync)
            .WithSummary("Soft-delete a document.");

        group.MapPost("/{id:guid}/restore", RestoreAsync)
            .WithSummary("Restore a soft-deleted document.");

        group.MapPost("/{id:guid}/purge", PurgeAsync)
            .WithSummary("Permanently delete a soft-deleted document and its file.");

        var attachments = app.MapGroup("/api/records/{recordId:guid}/documents/{documentId:guid}")
            .WithTags("Documents")
            .RequireAuthorization();

        attachments.MapPut("/", AttachAsync).WithSummary("Attach a document to a medical record.");
        attachments.MapDelete("/", DetachAsync).WithSummary("Detach a document from a medical record.");

        return app;
    }

    private static async Task<Results<Created<DocumentDto>, ValidationProblem, ProblemHttpResult>> UploadAsync(
        AppDbContext db,
        IAuditService audit,
        IBlobStorage storage,
        IOptions<StorageOptions> storageOptions,
        ClaimsPrincipal user,
        IFormFile file,
        // Optional form parameters are bound as nullable; form binding does not honor C# defaults.
        [FromForm] DocumentType? documentType,
        [FromForm] DateTimeOffset? documentDate,
        [FromForm] DocumentSource? source,
        [FromForm] string? description,
        [FromForm] Guid? recordId,
        [FromForm] bool? allowDuplicate,
        CancellationToken ct)
    {
        var validated = await FileTypeSniffer.ValidateAsync(file, storageOptions.Value.MaxUploadBytes, ct);
        if (validated is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Unsupported file.",
                detail: "Upload a PDF, JPEG, PNG or WebP file whose content matches its type, no larger than " +
                        $"{storageOptions.Value.MaxUploadBytes / (1024 * 1024)} MB.");
        }

        var fileName = file.FileName.Trim();
        if (fileName.Length is 0 or > 255)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["fileName"] = ["File name must be between 1 and 255 characters."],
            });
        }

        if (description is { Length: > 2000 })
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["description"] = ["Description must be at most 2,000 characters."],
            });
        }

        var (sha256, fileType) = validated.Value;
        var duplicate = await db.Documents.FirstOrDefaultAsync(d => d.Sha256 == sha256, ct);
        if (allowDuplicate != true && duplicate is not null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Duplicate document.",
                detail: $"An identical file was already uploaded as \"{duplicate.OriginalFileName}\".",
                extensions: new Dictionary<string, object?> { ["duplicateOf"] = duplicate.Id });
        }

        if (recordId is not null &&
            !await db.MedicalRecords.AnyAsync(r => r.Id == recordId, ct))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["recordId"] = ["Record does not exist."],
            });
        }

        // The storage key is generated here; its extension comes from validated content,
        // never from the client-provided file name.
        var key = $"docs/{sha256[..2]}/{Guid.CreateVersion7():N}.{fileType.Extension}";
        var now = DateTimeOffset.UtcNow;
        var actor = user.Identity?.Name;

        var document = new Document
        {
            OriginalFileName = fileName,
            StoredKey = key,
            MimeType = fileType.MimeType,
            SizeBytes = file.Length,
            Sha256 = sha256,
            DocumentType = documentType ?? DocumentType.Other,
            DocumentDate = documentDate?.ToUniversalTime(),
            Source = source ?? DocumentSource.OriginalScan,
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            RecordId = recordId,
            UploadedAt = now,
            UploadedBy = actor,
        };

        await storage.SaveAsync(key, file.OpenReadStream(), ct);
        db.Documents.Add(document);
        audit.Add(DocumentAudit.Uploaded, DocumentAudit.EntityType, document.Id, actor, new
        {
            fileName = document.OriginalFileName,
            sizeBytes = document.SizeBytes,
            sha256,
            recordId = document.RecordId,
        });
        await db.SaveChangesAsync(ct);
        if (document.RecordId is not null)
        {
            await db.Entry(document).Reference(d => d.Record).LoadAsync(ct);
        }

        return TypedResults.Created($"/api/documents/{document.Id}", DocumentMapper.ToDto(document));
    }

    private static async Task<Ok<PagedResult<DocumentDto>>> ListAsync(
        AppDbContext db, [AsParameters] DocumentListQuery query, CancellationToken ct)
    {
        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<Document> documents = db.Documents;
        if (query.Status != DocumentStatus.Active)
        {
            documents = documents.IgnoreQueryFilters();
            if (query.Status == DocumentStatus.Deleted)
            {
                documents = documents.Where(d => d.DeletedAt != null);
            }
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            documents = documents.Where(d =>
                EF.Functions.ILike(d.OriginalFileName, $"%{term}%") ||
                (d.Description != null && EF.Functions.ILike(d.Description, $"%{term}%")));
        }

        if (query.DocumentType is { } type)
        {
            documents = documents.Where(d => d.DocumentType == type);
        }

        if (query.RecordId is { } recordId)
        {
            documents = documents.Where(d => d.RecordId == recordId);
        }

        if (query.Unattached == true)
        {
            documents = documents.Where(d => d.RecordId == null);
        }

        var total = await documents.CountAsync(ct);
        var items = await documents
            .OrderByDescending(d => d.UploadedAt)
            .ThenByDescending(d => d.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(d => d.Record)
            .ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<DocumentDto>(
            [.. items.Select(DocumentMapper.ToDto)], total, page, pageSize));
    }

    private static async Task<Results<Ok<DocumentDto>, NotFound>> GetByIdAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var document = await db.Documents
            .IgnoreQueryFilters()
            .Include(d => d.Record)
            .FirstOrDefaultAsync(d => d.Id == id, ct);

        return document is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(DocumentMapper.ToDto(document));
    }

    private static async Task<Results<FileStreamHttpResult, NotFound, ProblemHttpResult>> GetContentAsync(
        AppDbContext db, IBlobStorage storage, Guid id, CancellationToken ct)
    {
        var document = await db.Documents
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (document is null)
        {
            return TypedResults.NotFound();
        }

        var stream = await storage.OpenReadAsync(document.StoredKey, ct);
        return stream is null
            ? TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "File content is missing.",
                detail: "The metadata exists but the stored file could not be found.")
            : TypedResults.Stream(stream, document.MimeType, enableRangeProcessing: true);
    }

    private static async Task<Results<Ok<DocumentDto>, NotFound, ValidationProblem>> UpdateAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, UpdateDocumentRequest request, CancellationToken ct)
    {
        if (request.Description is { Length: > 2000 })
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["description"] = ["Description must be at most 2,000 characters."],
            });
        }

        var document = await db.Documents
            .IgnoreQueryFilters()
            .Include(d => d.Record)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (document is null)
        {
            return TypedResults.NotFound();
        }

        var changes = new List<string>();
        if (document.DocumentType != request.DocumentType) changes.Add("documentType");
        if (document.DocumentDate != request.DocumentDate) changes.Add("documentDate");
        if (document.Source != request.Source) changes.Add("source");
        var newDescription = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (document.Description != newDescription) changes.Add("description");

        document.DocumentType = request.DocumentType;
        document.DocumentDate = request.DocumentDate?.ToUniversalTime();
        document.Source = request.Source;
        document.Description = newDescription;

        if (changes.Count > 0)
        {
            document.UpdatedAt = DateTimeOffset.UtcNow;
            document.UpdatedBy = user.Identity?.Name;
            audit.Add(DocumentAudit.MetadataUpdated, DocumentAudit.EntityType, document.Id, document.UpdatedBy,
                new { changed = changes });
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(DocumentMapper.ToDto(document));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var document = await db.Documents
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (document is null)
        {
            return TypedResults.NotFound();
        }

        if (document.DeletedAt is null)
        {
            document.DeletedAt = DateTimeOffset.UtcNow;
            document.DeletedBy = user.Identity?.Name;
            audit.Add(DocumentAudit.Deleted, DocumentAudit.EntityType, document.Id, document.DeletedBy);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<DocumentDto>, NotFound>> RestoreAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var document = await db.Documents
            .IgnoreQueryFilters()
            .Include(d => d.Record)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (document is null)
        {
            return TypedResults.NotFound();
        }

        if (document.DeletedAt is not null)
        {
            document.DeletedAt = null;
            document.DeletedBy = null;
            audit.Add(DocumentAudit.Restored, DocumentAudit.EntityType, document.Id, user.Identity?.Name);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(DocumentMapper.ToDto(document));
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> PurgeAsync(
        AppDbContext db, IAuditService audit, IBlobStorage storage, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var document = await db.Documents
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        if (document is null)
        {
            return TypedResults.NotFound();
        }

        if (document.DeletedAt is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Document is not deleted.",
                detail: "Move the document to trash before purging it.");
        }

        audit.Add(DocumentAudit.Purged, DocumentAudit.EntityType, document.Id, user.Identity?.Name,
            new { fileName = document.OriginalFileName, sha256 = document.Sha256 });
        await storage.DeleteAsync(document.StoredKey, ct);
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<DocumentDto>, NotFound, ProblemHttpResult>> AttachAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid recordId, Guid documentId, CancellationToken ct)
    {
        var record = await db.MedicalRecords.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == recordId, ct);
        if (record is null)
        {
            return TypedResults.NotFound();
        }

        var document = await db.Documents.IgnoreQueryFilters().Include(d => d.Record).FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (document is null)
        {
            return TypedResults.NotFound();
        }

        if (document.RecordId is { } current && current != recordId)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Document is attached to another record.",
                detail: "Detach it first, or attach it when uploading.");
        }

        if (document.RecordId != recordId)
        {
            document.RecordId = recordId;
            audit.Add(DocumentAudit.Attached, DocumentAudit.EntityType, document.Id, user.Identity?.Name,
                new { recordId, recordTitle = record.Title });
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.Ok(DocumentMapper.ToDto(document));
    }

    private static async Task<Results<NoContent, NotFound>> DetachAsync(
        AppDbContext db, IAuditService audit, ClaimsPrincipal user, Guid recordId, Guid documentId, CancellationToken ct)
    {
        var document = await db.Documents.IgnoreQueryFilters().FirstOrDefaultAsync(d => d.Id == documentId, ct);
        if (document is null || document.RecordId != recordId)
        {
            return TypedResults.NotFound();
        }

        document.RecordId = null;
        audit.Add(DocumentAudit.Detached, DocumentAudit.EntityType, document.Id, user.Identity?.Name, new { recordId });
        await db.SaveChangesAsync(ct);

        return TypedResults.NoContent();
    }
}

public static class DocumentAudit
{
    public const string EntityType = "Document";

    public const string Uploaded = "document.uploaded";
    public const string MetadataUpdated = "document.metadata_updated";
    public const string Attached = "document.attached";
    public const string Detached = "document.detached";
    public const string Deleted = "document.deleted";
    public const string Restored = "document.restored";
    public const string Purged = "document.purged";
}
