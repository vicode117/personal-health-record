using System.Text;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Ai;

namespace PersonalHealthRecords.Api.Features.Ask;

/// <summary>
/// Rebuilds the semantic index from confirmed data only, and answers questions with
/// grounded, source-cited responses (spec §19-20).
/// </summary>
public sealed class AskService(AppDbContext db, IAiClient ai, ILogger<AskService> logger)
{
    public async Task<int> RebuildAsync(string actor, CancellationToken cancellationToken)
    {
        var units = await CollectIndexableUnits(cancellationToken);

        db.SemanticChunks.RemoveRange(db.SemanticChunks);
        await db.SaveChangesAsync(cancellationToken);

        var model = ai.Options.EmbeddingModel;
        var now = DateTimeOffset.UtcNow;
        foreach (var unit in units)
        {
            db.SemanticChunks.Add(new SemanticChunk
            {
                Kind = unit.Kind,
                RefId = unit.RefId,
                RecordId = unit.RecordId,
                DocumentId = unit.DocumentId,
                Text = unit.Text,
                Embedding = new Vector(await ai.EmbedAsync(unit.Text, cancellationToken)),
                Model = model,
                CreatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Semantic index rebuilt by {Actor}: {Count} chunks", actor, units.Count);
        return units.Count;
    }

    private async Task<List<(string Kind, Guid RefId, Guid? RecordId, Guid? DocumentId, string Text)>> CollectIndexableUnits(
        CancellationToken cancellationToken)
    {
        var units = new List<(string, Guid, Guid?, Guid?, string)>();

        var records = await db.MedicalRecords
            .Select(r => new { r.Id, r.Title, r.RecordType, r.Summary, r.Provider, r.Facility, r.OccurredAt })
            .ToListAsync(cancellationToken);
        foreach (var r in records)
        {
            var parts = new StringBuilder("Medical record: ").Append(r.Title)
                .Append("\nType: ").Append(r.RecordType)
                .Append("\nDate: ").Append(r.OccurredAt.ToString("yyyy-MM-dd"));
            if (r.Provider is not null) parts.Append("\nProvider: ").Append(r.Provider);
            if (r.Facility is not null) parts.Append("\nFacility: ").Append(r.Facility);
            if (r.Summary is not null) parts.Append("\nSummary: ").Append(r.Summary);
            units.Add(("record", r.Id, r.Id, null, parts.ToString()));
        }

        var labs = await db.LabResults
            .Select(x => new { x.Id, x.RecordId, x.SourceDocumentId, x.TestName, x.Value, x.Unit, x.ReferenceRange, x.AbnormalFlag, x.ObservedAt, x.Notes })
            .ToListAsync(cancellationToken);
        foreach (var x in labs)
        {
            var parts = new StringBuilder("Lab result: ").Append(x.TestName).Append(" = ").Append(x.Value);
            if (x.Unit is not null) parts.Append(' ').Append(x.Unit);
            if (x.ReferenceRange is not null) parts.Append("\nReference range: ").Append(x.ReferenceRange);
            parts.Append("\nFlag: ").Append(x.AbnormalFlag);
            parts.Append("\nObserved: ").Append(x.ObservedAt.ToString("yyyy-MM-dd"));
            if (x.Notes is not null) parts.Append("\nNotes: ").Append(x.Notes);
            units.Add(("lab_result", x.Id, x.RecordId, x.SourceDocumentId, parts.ToString()));
        }

        var medications = await db.Medications
            .Select(x => new { x.Id, x.RecordId, x.SourceDocumentId, x.Name, x.Dose, x.Frequency, x.Route, x.StartedAt, x.EndedAt, x.Notes })
            .ToListAsync(cancellationToken);
        foreach (var x in medications)
        {
            var parts = new StringBuilder("Medication: ").Append(x.Name);
            if (x.Dose is not null) parts.Append(' ').Append(x.Dose);
            if (x.Frequency is not null) parts.Append(", ").Append(x.Frequency);
            if (x.Route is not null) parts.Append(" (").Append(x.Route).Append(')');
            parts.Append('\n').Append(x.EndedAt is null ? "Still taking" : $"Ended: {x.EndedAt:yyyy-MM-dd}");
            if (x.StartedAt is not null) parts.Append($"\nStarted: {x.StartedAt:yyyy-MM-dd}");
            if (x.Notes is not null) parts.Append("\nNotes: ").Append(x.Notes);
            units.Add(("medication", x.Id, x.RecordId, x.SourceDocumentId, parts.ToString()));
        }

        var conditions = await db.Conditions
            .Select(x => new { x.Id, x.RecordId, x.SourceDocumentId, x.Name, x.Status, x.DiagnosedAt, x.Notes })
            .ToListAsync(cancellationToken);
        foreach (var x in conditions)
        {
            var parts = new StringBuilder("Condition: ").Append(x.Name).Append(" (").Append(x.Status).Append(')');
            if (x.DiagnosedAt is not null) parts.Append($"\nDiagnosed: {x.DiagnosedAt:yyyy-MM-dd}");
            if (x.Notes is not null) parts.Append("\nNotes: ").Append(x.Notes);
            units.Add(("condition", x.Id, x.RecordId, x.SourceDocumentId, parts.ToString()));
        }

        var allergies = await db.Allergies
            .Select(x => new { x.Id, x.RecordId, x.SourceDocumentId, x.Substance, x.Severity, x.Reaction, x.Notes })
            .ToListAsync(cancellationToken);
        foreach (var x in allergies)
        {
            var parts = new StringBuilder("Allergy: ").Append(x.Substance).Append(" (severity: ").Append(x.Severity).Append(')');
            if (x.Reaction is not null) parts.Append("\nReaction: ").Append(x.Reaction);
            if (x.Notes is not null) parts.Append("\nNotes: ").Append(x.Notes);
            units.Add(("allergy", x.Id, x.RecordId, x.SourceDocumentId, parts.ToString()));
        }

        return units;
    }

    /// <summary>Semantic search over the index; returns chunks ordered by similarity.</summary>
    public async Task<IReadOnlyList<SemanticChunk>> SearchAsync(string question, int topK, CancellationToken cancellationToken)
    {
        var questionVector = new Vector(await ai.EmbedAsync(question, cancellationToken));
        var chunks = await db.SemanticChunks
            .OrderBy(c => c.Embedding!.CosineDistance(questionVector))
            .Take(topK)
            .ToListAsync(cancellationToken);
        return chunks;
    }

    /// <summary>Builds the grounded question prompt from search results.</summary>
    public static string BuildUserPrompt(string question, IReadOnlyList<SemanticChunk> chunks)
    {
        var excerpts = string.Join("\n\n", chunks.Select((c, i) => $"[{i + 1}] ({c.Kind}) {c.Text}"));
        return $"Excerpts from the user's medical records:\n\n{excerpts}\n\nQuestion: {question}";
    }
}
