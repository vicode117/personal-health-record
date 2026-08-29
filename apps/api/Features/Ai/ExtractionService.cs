using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Storage;

namespace PersonalHealthRecords.Api.Features.Ai;

/// <summary>
/// Runs AI extraction over an uploaded document and stores the result as candidates for
/// human review. Extracted data is never merged into the authoritative tables here;
/// confirmation happens explicitly through the review endpoints (spec §12).
/// </summary>
public sealed class ExtractionService(
    AppDbContext db,
    IAiClient ai,
    IBlobStorage storage,
    ILogger<ExtractionService> logger)
{
    public const string PromptKey = "medical-extraction";
    public const string PromptVersion = "1";

    private static string SystemPrompt()
    {
        var assembly = Assembly.GetExecutingAssembly();
        // MSBuild replaces '-' with '_' in embedded resource names (folder medical-extraction
        // becomes medical_extraction), so the lookup applies the same transformation.
        var resourceName = $"PersonalHealthRecords.Api.Prompts.{PromptKey.Replace('-', '_')}.system-v{PromptVersion}.md";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded prompt '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Runs the extraction and returns the persisted run (with candidates).</summary>
    public async Task<ExtractionRun> ExtractAsync(Guid documentId, string actor, CancellationToken cancellationToken)
    {
        var document = await db.Documents
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken)
            ?? throw new InvalidOperationException("Document not found.");

        var run = new ExtractionRun
        {
            DocumentId = document.Id,
            PromptKey = PromptKey,
            PromptVersion = PromptVersion,
            Model = ai.Options.Model,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = actor,
        };

        try
        {
            var bytes = await ReadDocumentBytesAsync(document, cancellationToken);

            // Text-first: digital PDFs are sent as extracted text (works with any model and
            // keeps grounding verbatim); scanned documents and images go to a vision model.
            string userPrompt;
            byte[]? image = null;
            string imageMimeType = "";
            if (document.MimeType == "application/pdf")
            {
                var pdfText = PdfTextExtractor.ExtractText(bytes);
                if (pdfText is not null)
                {
                    var trimmed = pdfText.Length > 20_000 ? pdfText[..20_000] : pdfText;
                    userPrompt = BuildTextPrompt(document, trimmed);
                }
                else
                {
                    userPrompt = BuildMetadataPrompt(document);
                    image = bytes;
                    imageMimeType = document.MimeType;
                }
            }
            else
            {
                userPrompt = BuildMetadataPrompt(document);
                image = bytes;
                imageMimeType = document.MimeType;
            }

            var raw = await ai.CompleteAsync(SystemPrompt(), userPrompt, image, imageMimeType, cancellationToken);

            run.RawResponse = raw;
            foreach (var candidate in ParseCandidates(raw))
            {
                run.Candidates.Add(candidate);
            }

            run.Status = ExtractionRunStatus.Completed;
            run.CompletedAt = DateTimeOffset.UtcNow;
            logger.LogInformation(
                "Extraction run {RunId} for document {DocumentId} ({Mode}) produced {Count} candidates",
                run.Id, document.Id, image is null ? "text" : "vision", run.Candidates.Count);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            run.Status = ExtractionRunStatus.Failed;
            run.ErrorMessage = "The AI request failed. No data was extracted.";
            run.CompletedAt = DateTimeOffset.UtcNow;
            // The raw exception may contain provider details; never surface or store it verbatim.
            logger.LogWarning(exception, "Extraction run {RunId} for document {DocumentId} failed", run.Id, document.Id);
        }

        db.ExtractionRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        return run;
    }

    private async Task<byte[]> ReadDocumentBytesAsync(Document document, CancellationToken cancellationToken)
    {
        var stream = await storage.OpenReadAsync(document.StoredKey, cancellationToken)
            ?? throw new InvalidOperationException("Document content is missing.");
        await using var streamRef = stream;
        using var memory = new MemoryStream();
        await streamRef.CopyToAsync(memory, cancellationToken);
        return memory.ToArray();
    }

    private static string BuildMetadataPrompt(Document document)
    {
        // Only document metadata goes into the prompt text — never patient-identifying context
        // beyond what the document itself contains.
        return $"Document file name: {document.OriginalFileName}\nDocument type: {document.DocumentType}\n"
               + "Extract every structured entry this document contains (see the attached page image).";
    }

    private static string BuildTextPrompt(Document document, string extractedText)
    {
        return $"Document file name: {document.OriginalFileName}\nDocument type: {document.DocumentType}\n\n"
               + "The full text of the document follows. Extract every structured entry it contains.\n\n"
               + "--- DOCUMENT TEXT START ---\n"
               + extractedText
               + "\n--- DOCUMENT TEXT END ---";
    }

    public static List<ExtractionCandidate> ParseCandidates(string raw)
    {
        var candidates = new List<ExtractionCandidate>();
        string json = raw.Trim();
        if (json.StartsWith("```", StringComparison.Ordinal))
        {
            // Tolerate models that wrap JSON in a code fence despite instructions.
            var start = json.IndexOf('{');
            var end = json.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                return candidates;
            }

            json = json[start..(end + 1)];
        }

        JsonElement root;
        try
        {
            root = JsonSerializer.Deserialize<JsonElement>(json);
        }
        catch (JsonException)
        {
            return candidates;
        }

        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("candidates", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return candidates;
        }

        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("entryType", out var entryTypeElement)
                || !item.TryGetProperty("fields", out var fields)
                || fields.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var entryType = entryTypeElement.GetString() ?? "";
            var normalized = KnownEntryTypes.FirstOrDefault(t => t.Equals(entryType, StringComparison.OrdinalIgnoreCase));
            if (normalized is null)
            {
                continue;
            }

            var payload = fields.GetRawText();
            candidates.Add(new ExtractionCandidate
            {
                RunId = Guid.Empty,
                EntryType = normalized,
                Payload = payload,
                DisplayName = BuildDisplayName(normalized, fields),
                CreatedAt = DateTimeOffset.UtcNow,
            });
        }

        return candidates;
    }

    public static readonly string[] KnownEntryTypes = ["LabResult", "Medication", "Condition", "Allergy"];

    private static string BuildDisplayName(string entryType, JsonElement fields)
    {
        string First(params string[] names)
        {
            foreach (var name in names)
            {
                if (fields.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                {
                    var text = value.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return text;
                    }
                }
            }

            return "(no name)";
        }

        return entryType switch
        {
            "LabResult" => $"{First("testName")} = {First("value")}",
            "Medication" => First("name"),
            "Condition" => First("name"),
            "Allergy" => First("substance"),
            _ => "(unknown entry)",
        };
    }
}
