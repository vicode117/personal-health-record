using Pgvector;

namespace PersonalHealthRecords.Api.Domain;

/// <summary>
/// One embedding unit for semantic search. Chunks are built from user-confirmed data only
/// (records, lab results, medications, conditions, allergies) — never from raw AI output.
/// </summary>
public sealed class SemanticChunk
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>record | lab_result | medication | condition | allergy.</summary>
    public required string Kind { get; set; }

    /// <summary>The referenced entity's id (MedicalRecord, LabResult, ...).</summary>
    public required Guid RefId { get; set; }

    /// <summary>The record the entry belongs to, for building source links.</summary>
    public Guid? RecordId { get; set; }

    /// <summary>Set when the entry has a source document; lets answers cite original files.</summary>
    public Guid? DocumentId { get; set; }

    public required string Text { get; set; }

    public required Vector Embedding { get; set; }

    public required string Model { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A source citation attached to an Ask My Records answer.</summary>
public sealed record AskSource(
    string Kind,
    Guid RefId,
    Guid? RecordId,
    Guid? DocumentId,
    string Label,
    string Snippet);
