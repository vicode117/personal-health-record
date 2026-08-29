namespace PersonalHealthRecords.Api.Domain;

public sealed class Tag
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Display name. Uniqueness is enforced case-insensitively at the application layer.</summary>
    public required string Name { get; set; }

    public List<MedicalRecord> Records { get; set; } = [];
}
