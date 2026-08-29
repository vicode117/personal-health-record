namespace PersonalHealthRecords.Api.Domain;

/// <summary>
/// Simple audit trail for meaningful actions on medical information.
/// Intentionally not event sourcing — a plain append-only table.
/// </summary>
public sealed class AuditEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>e.g. record.created, record.updated, record.deleted, record.restored, record.purged.</summary>
    public required string Action { get; set; }

    public required string EntityType { get; set; }

    public Guid EntityId { get; set; }

    public string? Actor { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>Optional structured details (changed fields etc.). Never contains medical content itself.</summary>
    public string? Details { get; set; }
}
