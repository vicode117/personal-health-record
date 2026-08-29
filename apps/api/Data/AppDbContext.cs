using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // PostgreSQL timestamptz only accepts offset 0; timestamps are normalized to UTC
        // no matter what offset a client sent.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
    }

    private sealed class UtcDateTimeOffsetConverter()
        : ValueConverter<DateTimeOffset, DateTimeOffset>(
            v => v.ToUniversalTime(),
            v => v)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MedicalRecord>(e =>
        {
            e.ToTable("medical_records");
            e.Property(r => r.Title).HasMaxLength(200).IsRequired();
            e.Property(r => r.Provider).HasMaxLength(200);
            e.Property(r => r.Facility).HasMaxLength(200);
            e.Property(r => r.Summary).HasMaxLength(10_000);
            e.Property(r => r.RecordType).HasConversion<string>().HasMaxLength(40);
            e.Property(r => r.Source).HasConversion<string>().HasMaxLength(40);
            e.Property(r => r.CreatedBy).HasMaxLength(100);
            e.Property(r => r.UpdatedBy).HasMaxLength(100);
            e.Property(r => r.DeletedBy).HasMaxLength(100);
            e.HasIndex(r => r.OccurredAt);
            e.HasIndex(r => r.RecordType);
            e.HasIndex(r => r.DeletedAt);
            e.HasQueryFilter(r => r.DeletedAt == null);
            e.HasMany(r => r.Tags)
                .WithMany(t => t.Records)
                .UsingEntity<RecordTag>(
                    j => j.HasOne(rt => rt.Tag).WithMany().HasForeignKey(rt => rt.TagId),
                    j => j.HasOne(rt => rt.Record).WithMany().HasForeignKey(rt => rt.RecordId),
                    j => j.HasKey(rt => new { rt.RecordId, rt.TagId }));
        });

        // Matching query filter so joins to soft-deleted records are excluded too
        // (resolves the required-end query filter warning; trash paths use IgnoreQueryFilters).
        modelBuilder.Entity<RecordTag>()
            .HasQueryFilter(rt => rt.Record.DeletedAt == null);

        modelBuilder.Entity<Document>(e =>
        {
            e.ToTable("documents");
            e.Property(d => d.OriginalFileName).HasMaxLength(255).IsRequired();
            e.Property(d => d.StoredKey).HasMaxLength(200).IsRequired();
            e.Property(d => d.MimeType).HasMaxLength(100).IsRequired();
            e.Property(d => d.Sha256).HasMaxLength(64).IsRequired();
            e.Property(d => d.DocumentType).HasConversion<string>().HasMaxLength(40);
            e.Property(d => d.Source).HasConversion<string>().HasMaxLength(40);
            e.Property(d => d.Description).HasMaxLength(2_000);
            e.Property(d => d.UploadedBy).HasMaxLength(100);
            e.Property(d => d.UpdatedBy).HasMaxLength(100);
            e.Property(d => d.DeletedBy).HasMaxLength(100);
            e.HasIndex(d => d.Sha256);
            e.HasIndex(d => d.RecordId);
            e.HasIndex(d => d.DeletedAt);
            e.HasQueryFilter(d => d.DeletedAt == null);
            e.HasOne(d => d.Record)
                .WithMany()
                .HasForeignKey(d => d.RecordId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Tag>(e =>
        {
            e.ToTable("tags");
            e.Property(t => t.Name).HasMaxLength(50).IsRequired();
            e.HasIndex(t => t.Name).IsUnique();
        });

        modelBuilder.Entity<AuditEvent>(e =>
        {
            e.ToTable("audit_events");
            e.Property(a => a.Action).HasMaxLength(60).IsRequired();
            e.Property(a => a.EntityType).HasMaxLength(60).IsRequired();
            e.Property(a => a.Actor).HasMaxLength(100);
            e.Property(a => a.Details).HasColumnType("jsonb");
            e.HasIndex(a => new { a.EntityType, a.EntityId });
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(u => u.Username).HasMaxLength(100).IsRequired();
            e.HasIndex(u => u.Username).IsUnique();
        });
    }
}
