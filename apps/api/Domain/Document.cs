namespace PersonalHealthRecords.Api.Domain;

public enum DocumentType
{
    LabReport,
    ImagingReport,
    Prescription,
    OutpatientReport,
    PhysicalExamination,
    DischargeSummary,
    VaccinationRecord,
    Other,
}

public enum DocumentSource
{
    OriginalScan,
    PortalDownload,
    Other,
}

/// <summary>
/// An uploaded medical document (PDF report, photo of a paper report, ...).
/// The stored file is immutable: corrections are new documents, never overwrites.
/// The original bytes are authoritative; AI extraction (later slices) will produce
/// separate derived data that references the document as its source.
/// </summary>
public sealed class Document
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>The user-facing file name as uploaded. Never used to address the file on disk.</summary>
    public required string OriginalFileName { get; set; }

    /// <summary>Storage key generated at upload time. Extension comes from validated content, not the client.</summary>
    public required string StoredKey { get; set; }

    public required string MimeType { get; set; }

    public long SizeBytes { get; set; }

    /// <summary>Hex SHA-256 of the original bytes; used for duplicate detection and identity.</summary>
    public required string Sha256 { get; set; }

    public DocumentType DocumentType { get; set; } = DocumentType.Other;

    /// <summary>Date the document refers to (e.g. report date), if known.</summary>
    public DateTimeOffset? DocumentDate { get; set; }

    public DocumentSource Source { get; set; } = DocumentSource.OriginalScan;

    public string? Description { get; set; }

    /// <summary>The medical record this document belongs to, if attached.</summary>
    public Guid? RecordId { get; set; }

    public MedicalRecord? Record { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    public string? UploadedBy { get; set; }

    /// <summary>Metadata updates never touch the file; tracked like on records.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}
