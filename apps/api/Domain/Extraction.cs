namespace PersonalHealthRecords.Api.Domain;

public enum ExtractionRunStatus
{
    Pending,
    Completed,
    Failed,
}

public enum ReviewStatus
{
    Pending,
    Confirmed,
    Corrected,
    Rejected,
}

/// <summary>
/// One AI extraction attempt over one document. The raw model response is kept for
/// provenance and debugging; nothing here is authoritative medical data.
/// </summary>
public sealed class ExtractionRun
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required Guid DocumentId { get; set; }

    public Document? Document { get; set; }

    /// <summary>Prompt family name, e.g. "medical-extraction".</summary>
    public required string PromptKey { get; set; }

    /// <summary>Version of the prompt used (file Prompts/{key}/system-v{version}.md).</summary>
    public required string PromptVersion { get; set; }

    public required string Model { get; set; }

    public ExtractionRunStatus Status { get; set; } = ExtractionRunStatus.Pending;

    public string? ErrorMessage { get; set; }

    /// <summary>Full model response, kept verbatim for provenance (never shown as medical truth).</summary>
    public string? RawResponse { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public List<ExtractionCandidate> Candidates { get; set; } = [];
}

/// <summary>
/// One AI-proposed entry awaiting review. Payload is stored verbatim; it becomes real
/// medical data only after the user confirms or corrects it (spec §12).
/// </summary>
public sealed class ExtractionCandidate
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required Guid RunId { get; set; }

    public ExtractionRun? Run { get; set; }

    /// <summary>LabResult | Medication | Condition | Allergy | Unknown.</summary>
    public required string EntryType { get; set; }

    /// <summary>Candidate fields as extracted, stored verbatim (jsonb). Not authoritative data.</summary>
    public required string Payload { get; set; }

    /// <summary>Short human-readable summary for the review queue.</summary>
    public required string DisplayName { get; set; }

    public ReviewStatus Status { get; set; } = ReviewStatus.Pending;

    /// <summary>The created record/lab-result/... row once confirmed or corrected.</summary>
    public Guid? ConfirmedEntryId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public string? ReviewedBy { get; set; }
}
