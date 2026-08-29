using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Features.Documents;

public enum DocumentStatus
{
    Active,
    Deleted,
    All,
}

public sealed record DocumentDto(
    Guid Id,
    string OriginalFileName,
    string MimeType,
    long SizeBytes,
    string Sha256,
    DocumentType DocumentType,
    DateTimeOffset? DocumentDate,
    DocumentSource Source,
    string? Description,
    Guid? RecordId,
    string? RecordTitle,
    DateTimeOffset UploadedAt,
    string? UploadedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    DateTimeOffset? DeletedAt);

[Description("Metadata supplied alongside the uploaded file.")]
public sealed record UploadDocumentRequest(
    [property: Description("The file to store (PDF, JPEG, PNG or WebP).")] IFormFile File,
    DocumentType DocumentType,
    DateTimeOffset? DocumentDate,
    DocumentSource Source,
    string? Description,
    [property: Description("Attach the document to this medical record on upload.")] Guid? RecordId,
    [property: Description("Allow storing an identical file (same SHA-256) again.")]
    bool AllowDuplicate = false);

public sealed record UpdateDocumentRequest(
    DocumentType DocumentType,
    DateTimeOffset? DocumentDate,
    DocumentSource Source,
    string? Description);

[Description("Query parameters for the document list.")]
public sealed record DocumentListQuery(
    [property: Description("Free-text search across file name and description.")]
    [FromQuery(Name = "q")]
    string? Q,
    [FromQuery(Name = "documentType")] DocumentType? DocumentType,
    [property: Description("Only documents attached to this record.")]
    [FromQuery(Name = "recordId")]
    Guid? RecordId,
    [property: Description("Only documents not attached to any record.")]
    [FromQuery(Name = "unattached")]
    bool? Unattached,
    [FromQuery(Name = "status")] DocumentStatus Status = DocumentStatus.Active,
    [FromQuery(Name = "page")] int Page = 1,
    [FromQuery(Name = "pageSize")] int PageSize = 20);

internal static class DocumentMapper
{
    public static DocumentDto ToDto(Document d) => new(
        d.Id,
        d.OriginalFileName,
        d.MimeType,
        d.SizeBytes,
        d.Sha256,
        d.DocumentType,
        d.DocumentDate,
        d.Source,
        d.Description,
        d.RecordId,
        d.Record?.Title,
        d.UploadedAt,
        d.UploadedBy,
        d.UpdatedAt,
        d.UpdatedBy,
        d.DeletedAt);
}
