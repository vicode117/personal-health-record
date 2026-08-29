namespace PersonalHealthRecords.Api.Domain;

/// <summary>
/// The central concept: something that happened or was recorded at a point in time.
/// Specialized entities (lab results, documents, ...) will reference this record in later slices.
/// </summary>
public sealed class MedicalRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public RecordType RecordType { get; set; }

    public required string Title { get; set; }

    /// <summary>When the medical event happened (drives the timeline).</summary>
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>When the information was documented, if different from the event date.</summary>
    public DateTimeOffset? RecordedAt { get; set; }

    public string? Provider { get; set; }

    public string? Facility { get; set; }

    public string? Summary { get; set; }

    /// <summary>Provenance: where this record came from. Self-entered data is authoritative user data.</summary>
    public RecordSource Source { get; set; } = RecordSource.SelfEntered;

    public List<Tag> Tags { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    /// <summary>Soft delete. Non-null hides the record from normal queries until restored or purged.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}
