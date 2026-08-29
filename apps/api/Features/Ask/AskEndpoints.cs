using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Ai;

namespace PersonalHealthRecords.Api.Features.Ask;

public sealed record AskRequest(string Question);

public sealed record AskStatusDto(bool AiEnabled, int IndexedChunks, string? EmbeddingModel);

public sealed record ReindexResultDto(int Chunks);

public static class AskEndpoints
{
    public const string PromptKey = "record-qa";
    public const string PromptVersion = "1";
    private const int TopK = 6;

    private static string SystemPrompt()
    {
        var assembly = typeof(AskEndpoints).Assembly;
        // MSBuild replaces '-' with '_' in embedded resource names.
        var resourceName = $"PersonalHealthRecords.Api.Prompts.{PromptKey.Replace('-', '_')}.system-v{PromptVersion}.md";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded prompt '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IEndpointRouteBuilder MapAskEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/ask")
            .WithTags("Ask My Records")
            .RequireAuthorization();

        group.MapGet("/status", async (AppDbContext db, IAiClient ai, CancellationToken ct) =>
            {
                var indexed = await db.SemanticChunks.CountAsync(ct);
                return TypedResults.Ok(new AskStatusDto(ai.Options.IsEnabled, indexed, ai.Options.EmbeddingModel));
            })
            .WithSummary("Whether Ask is usable and how much is indexed.");

        // All-special-parameter lambdas are misread as RequestDelegate; resolve services
        // explicitly from request services instead.
        group.MapPost("/reindex", async (HttpContext context) =>
            {
                var ask = context.RequestServices.GetRequiredService<AskService>();
                var ai = context.RequestServices.GetRequiredService<IAiClient>();
                var audit = context.RequestServices.GetRequiredService<IAuditService>();
                if (!ai.Options.IsEnabled)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    await context.Response.WriteAsJsonAsync(
                        new ProblemDetails
                        {
                            Status = StatusCodes.Status503ServiceUnavailable,
                            Title = "AI is not configured.",
                            Detail = "Set Ai__BaseUrl and Ai__ApiKey to enable semantic indexing.",
                        },
                        options: null,
                        contentType: "application/problem+json",
                        context.RequestAborted);
                    return;
                }

                var count = await ask.RebuildAsync(context.User.Identity?.Name, context.RequestAborted);
                audit.Add("ask.reindexed", "SemanticIndex", Guid.Empty, context.User.Identity?.Name, new { chunks = count });
                await context.Response.WriteAsJsonAsync(new ReindexResultDto(count), context.RequestAborted);
            })
            .WithSummary("Rebuild the semantic index from confirmed records and health data.");

        group.MapPost("/", async (AppDbContext db, AskService ask, IAiClient ai,
                [FromBody] AskRequest request, HttpResponse response, CancellationToken ct) =>
            {
                await AskAsync(db, ask, ai, request, response, ct);
            })
            .WithSummary("Ask a question; streams the answer as SSE events and ends with the cited sources.");

        return app;
    }

    /// <summary>
    /// Streams an SSE response: {"delta": "..."} chunks, then {"sources": [...]} and [DONE].
    /// The answer is generated only from the top semantic matches over the user's own index.
    /// </summary>
    private static async Task AskAsync(
        AppDbContext db, AskService ask, IAiClient ai, AskRequest request, HttpResponse response,
        CancellationToken requestAborted)
    {
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream; charset=utf-8";

        async Task WriteSseAsync(string payload)
        {
            await response.WriteAsync($"data: {payload}\n\n", Encoding.UTF8, requestAborted);
            await response.Body.FlushAsync(requestAborted);
        }

        try
        {
            if (!ai.Options.IsEnabled)
            {
                await WriteSseAsync(JsonSerializer.Serialize(new
                {
                    error = "AI is not configured. Set Ai__BaseUrl and Ai__ApiKey first.",
                }));
                await WriteSseAsync("[DONE]");
                return;
            }

            var question = request.Question.Trim();
            if (question.Length == 0)
            {
                await WriteSseAsync(JsonSerializer.Serialize(new { error = "Ask a question first." }));
                await WriteSseAsync("[DONE]");
                return;
            }

            var chunks = await ask.SearchAsync(question, TopK, requestAborted);
            if (chunks.Count == 0)
            {
                await WriteSseAsync(JsonSerializer.Serialize(new
                {
                    error = "The semantic index is empty. Run “Rebuild index” first.",
                }));
                await WriteSseAsync("[DONE]");
                return;
            }

            await foreach (var delta in ai.StreamAsync(SystemPrompt(), AskService.BuildUserPrompt(question, chunks), requestAborted))
            {
                if (delta.Length == 0)
                {
                    continue;
                }

                await WriteSseAsync(JsonSerializer.Serialize(new { delta }));
            }

            var sources = chunks.Select(c => new AskSource(
                c.Kind,
                c.RefId,
                c.RecordId,
                c.DocumentId,
                LabelFor(c),
                c.Text.Length > 160 ? c.Text[..160] + "…" : c.Text));
            await WriteSseAsync(JsonSerializer.Serialize(new { sources }, JsonOptions()));
            await WriteSseAsync("[DONE]");
        }
        catch (OperationCanceledException) when (requestAborted.IsCancellationRequested)
        {
            // Client disconnected mid-stream; nothing to clean up.
        }
        catch (Exception exception)
        {
            if (!requestAborted.IsCancellationRequested)
            {
                await WriteSseAsync(JsonSerializer.Serialize(new { error = "The AI request failed. Please try again." }));
                await WriteSseAsync("[DONE]");
            }
        }
    }

    private static string LabelFor(SemanticChunk chunk)
    {
        var firstLine = chunk.Text.Split('\n', 2)[0];
        return chunk.Kind switch
        {
            "record" => firstLine["Medical record: ".Length..].Trim(),
            "lab_result" => firstLine["Lab result: ".Length..].Trim(),
            "medication" => firstLine["Medication: ".Length..].Trim(),
            "condition" => firstLine["Condition: ".Length..].Trim(),
            "allergy" => firstLine["Allergy: ".Length..].Trim(),
            _ => firstLine,
        };
    }

    private static JsonSerializerOptions JsonOptions() => new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
}
