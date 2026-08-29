namespace PersonalHealthRecords.Api.Domain;

/// <summary>
/// One structured laboratory measurement. The original text value, unit, and the reference
/// range printed on the source report are preserved verbatim (spec §16–17); the application
/// never derives an abnormal flag from hard-coded thresholds.
/// </summary>
public sealed class LabResult
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid? RecordId { get; set; }

    public MedicalRecord? Record { get; set; }

    /// <summary>The document this value was read from, when one exists (provenance).</summary>
    public Guid? SourceDocumentId { get; set; }

    public Document? SourceDocument { get; set; }

    public required string TestName { get; set; }

    /// <summary>The original value exactly as recorded ("5.7", "Negative", "&lt;0.1"). Authoritative.</summary>
    public required string Value { get; set; }

    /// <summary>Original unit as printed on the report ("mmol/L", "U/L").</summary>
    public string? Unit { get; set; }

    /// <summary>Original reference range as printed on the report ("3.5-5.5"). Never generated.</summary>
    public string? ReferenceRange { get; set; }

    /// <summary>What the source report states. NotReported means the report did not flag it.</summary>
    public AbnormalFlag AbnormalFlag { get; set; } = AbnormalFlag.NotReported;

    public DateTimeOffset ObservedAt { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}

public enum AbnormalFlag
{
    NotReported,
    Normal,
    Low,
    High,
    Abnormal,
    Critical,
}

/// <summary>A medication with an optional end date; an open end date means it is still taken.</summary>
public sealed class Medication
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid? RecordId { get; set; }

    public MedicalRecord? Record { get; set; }

    public Guid? SourceDocumentId { get; set; }

    public Document? SourceDocument { get; set; }

    public required string Name { get; set; }

    /// <summary>Original dose wording ("5 mg", "1 tablet").</summary>
    public string? Dose { get; set; }

    /// <summary>Original frequency wording ("once daily", "as needed").</summary>
    public string? Frequency { get; set; }

    public string? Route { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Open (null) means the medication is currently taken.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}

/// <summary>A diagnosed condition and whether it is currently active.</summary>
public sealed class Condition
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid? RecordId { get; set; }

    public MedicalRecord? Record { get; set; }

    public Guid? SourceDocumentId { get; set; }

    public Document? SourceDocument { get; set; }

    public required string Name { get; set; }

    public ConditionStatus Status { get; set; } = ConditionStatus.Active;

    public DateTimeOffset? DiagnosedAt { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}

public enum ConditionStatus
{
    Active,
    Resolved,
}

/// <summary>A known allergy: substance, reaction, and severity as reported.</summary>
public sealed class Allergy
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid? RecordId { get; set; }

    public MedicalRecord? Record { get; set; }

    public Guid? SourceDocumentId { get; set; }

    public Document? SourceDocument { get; set; }

    public required string Substance { get; set; }

    public AllergySeverity Severity { get; set; } = AllergySeverity.Unknown;

    /// <summary>Reaction as reported ("rash, hives").</summary>
    public string? Reaction { get; set; }

    public DateTimeOffset? IdentifiedAt { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}

public enum AllergySeverity
{
    Unknown,
    Mild,
    Moderate,
    Severe,
}
