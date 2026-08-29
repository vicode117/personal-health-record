using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Features.Audit;

public interface IAuditService
{
    /// <summary>Queues an audit event on the current DbContext; persisted when the caller saves.</summary>
    void Add(string action, string entityType, Guid entityId, string? actor, object? details = null);
}

public sealed class AuditService(AppDbContext db) : IAuditService
{
    public void Add(string action, string entityType, Guid entityId, string? actor, object? details = null)
    {
        db.AuditEvents.Add(new AuditEvent
        {
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Actor = actor,
            At = DateTimeOffset.UtcNow,
            Details = details is null ? null : System.Text.Json.JsonSerializer.Serialize(details),
        });
    }
}

public static class AuditLog
{
    public const string EntityType = "MedicalRecord";

    public const string Created = "record.created";
    public const string Updated = "record.updated";
    public const string Deleted = "record.deleted";
    public const string Restored = "record.restored";
    public const string Purged = "record.purged";
}
