using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<LabResult> LabResults => Set<LabResult>();
    public DbSet<Medication> Medications => Set<Medication>();
    public DbSet<Condition> Conditions => Set<Condition>();
    public DbSet<Allergy> Allergies => Set<Allergy>();
    public DbSet<ExtractionRun> ExtractionRuns => Set<ExtractionRun>();
    public DbSet<ExtractionCandidate> ExtractionCandidates => Set<ExtractionCandidate>();
    public DbSet<SemanticChunk> SemanticChunks => Set<SemanticChunk>();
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

        // Structured health data shares the same shape: optional record link, optional source
        // document (provenance), audit fields, soft delete. Columns stay relational; only
        // free-text fields preserve the original wording verbatim.
        ConfigureHealthEntry(modelBuilder.Entity<LabResult>(), "lab_results", x => x.DeletedAt == null, e =>
        {
            e.Property(x => x.TestName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Value).HasMaxLength(100).IsRequired();
            e.Property(x => x.Unit).HasMaxLength(50);
            e.Property(x => x.ReferenceRange).HasMaxLength(200);
            e.Property(x => x.AbnormalFlag).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.TestName, x.ObservedAt });
        });
        ConfigureHealthEntry(modelBuilder.Entity<Medication>(), "medications", x => x.DeletedAt == null, e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Dose).HasMaxLength(100);
            e.Property(x => x.Frequency).HasMaxLength(100);
            e.Property(x => x.Route).HasMaxLength(50);
            e.HasIndex(x => x.EndedAt);
        });
        ConfigureHealthEntry(modelBuilder.Entity<Condition>(), "conditions", x => x.DeletedAt == null, e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });
        ConfigureHealthEntry(modelBuilder.Entity<Allergy>(), "allergies", x => x.DeletedAt == null, e =>
        {
            e.Property(x => x.Substance).HasMaxLength(200).IsRequired();
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reaction).HasMaxLength(500);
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

        modelBuilder.Entity<ExtractionRun>(e =>
        {
            e.ToTable("extraction_runs");
            e.Property(r => r.PromptKey).HasMaxLength(60).IsRequired();
            e.Property(r => r.PromptVersion).HasMaxLength(20).IsRequired();
            e.Property(r => r.Model).HasMaxLength(100).IsRequired();
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.ErrorMessage).HasMaxLength(1_000);
            // Kept verbatim as text: model output may be malformed and must never be re-parsed as data.
            e.Property(r => r.RawResponse);
            e.Property(r => r.CreatedBy).HasMaxLength(100);
            e.HasIndex(r => r.DocumentId);
            e.HasIndex(r => r.Status);
            e.HasOne(r => r.Document).WithMany().HasForeignKey(r => r.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExtractionCandidate>(e =>
        {
            e.ToTable("extraction_candidates");
            e.Property(c => c.EntryType).HasMaxLength(20).IsRequired();
            e.Property(c => c.Payload).HasColumnType("jsonb");
            e.Property(c => c.DisplayName).HasMaxLength(300).IsRequired();
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.ReviewedBy).HasMaxLength(100);
            e.HasIndex(c => new { c.Status, c.RunId });
            e.HasOne(c => c.Run).WithMany(r => r.Candidates).HasForeignKey(c => c.RunId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SemanticChunk>(e =>
        {
            e.ToTable("semantic_chunks");
            e.Property(c => c.Kind).HasMaxLength(20).IsRequired();
            e.Property(c => c.Text).IsRequired();
            // Untyped vector column: dimensions come from the configured embedding model.
            e.Property(c => c.Embedding).HasColumnType("vector");
            e.Property(c => c.Model).HasMaxLength(100).IsRequired();
            e.HasIndex(c => c.DocumentId);
            e.HasIndex(c => c.RecordId);
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(u => u.Username).HasMaxLength(100).IsRequired();
            e.HasIndex(u => u.Username).IsUnique();
        });
    }

    private static void ConfigureHealthEntry<TEntity>(
        EntityTypeBuilder<TEntity> entity,
        string table,
        Expression<Func<TEntity, bool>> softDeleteFilter,
        Action<EntityTypeBuilder<TEntity>> configure)
        where TEntity : class
    {
        entity.ToTable(table);
        entity.Property("Notes").HasMaxLength(2_000);
        entity.Property("CreatedBy").HasMaxLength(100);
        entity.Property("UpdatedBy").HasMaxLength(100);
        entity.Property("DeletedBy").HasMaxLength(100);
        entity.HasIndex("DeletedAt");
        entity.HasQueryFilter(softDeleteFilter);
        entity.HasOne("Record").WithMany().HasForeignKey("RecordId").OnDelete(DeleteBehavior.SetNull);
        entity.HasOne("SourceDocument").WithMany().HasForeignKey("SourceDocumentId").OnDelete(DeleteBehavior.SetNull);
        configure(entity);
    }
}
