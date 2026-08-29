namespace PersonalHealthRecords.Api.Domain;

/// <summary>
/// Minimal user row so the data model can grow into multi-user support later.
/// The app currently provisions exactly one user from configuration.
/// </summary>
public sealed class AppUser
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Username { get; set; }

    public required string PasswordHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
