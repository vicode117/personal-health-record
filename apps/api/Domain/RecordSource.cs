namespace PersonalHealthRecords.Api.Domain;

/// <summary>
/// Where a record came from. This is the root of the provenance model: original source data
/// (self-entered, or read off an original document) is authoritative; anything AI-derived in
/// later slices is stored as separate, unverified-until-confirmed derived data.
/// </summary>
public enum RecordSource
{
    SelfEntered,
    ImportedDocument,
    Other,
}
