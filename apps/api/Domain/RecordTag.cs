namespace PersonalHealthRecords.Api.Domain;

/// <summary>Explicit many-to-many join entity between medical records and tags.</summary>
public sealed class RecordTag
{
    public Guid RecordId { get; set; }

    public MedicalRecord Record { get; set; } = null!;

    public Guid TagId { get; set; }

    public Tag Tag { get; set; } = null!;
}
