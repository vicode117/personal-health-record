using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace PersonalHealthRecords.Api.Features.Ai;

public sealed class AiOptions
{
    public string Provider { get; set; } = "openai-compatible";

    /// <summary>Model used for extraction and answers (vision-capable model recommended).</summary>
    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>OpenAI-compatible base URL, e.g. https://api.openai.com/v1</summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    public string ApiKey { get; set; } = "";

    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Embedding model + dimension for Ask My Records (must match the indexing run).</summary>
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";

    public int EmbeddingDimensions { get; set; } = 1536;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(BaseUrl);
}

/// <summary>
/// The application's entire AI boundary: an OpenAI-compatible chat endpoint and an
/// embeddings endpoint. Business code never talks to a provider SDK (spec §21).
/// </summary>
public interface IAiClient
{
    AiOptions Options { get; }

    /// <summary>Sends a chat completion (with optional image) and returns the message text.</summary>
    Task<string> CompleteAsync(string systemPrompt, string userText, byte[]? image, string imageMimeType, CancellationToken cancellationToken);

    /// <summary>Streams a chat completion as incremental text deltas.</summary>
    IAsyncEnumerable<string> StreamAsync(string systemPrompt, string userText, CancellationToken cancellationToken);

    Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken);
}

public sealed class AiClient(HttpClient http, AiOptions options) : IAiClient
{
    public AiOptions Options { get; } = options;

    public async Task<string> CompleteAsync(
        string systemPrompt, string userText, byte[]? image, string imageMimeType, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsync(
            "chat/completions",
            new StringContent(BuildChatBody(systemPrompt, userText, image, imageMimeType, stream: false), Encoding.UTF8, "application/json"),
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return payload.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemPrompt, string userText, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = new StringContent(
                BuildChatBody(systemPrompt, userText, image: null, imageMimeType: "", stream: true),
                Encoding.UTF8, "application/json"),
        };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (!line.StartsWith("data: ", StringComparison.Ordinal))
            {
                continue;
            }

            var data = line["data: ".Length..];
            if (data == "[DONE]")
            {
                yield break;
            }

            var chunk = JsonSerializer.Deserialize<JsonElement>(data);
            var delta = chunk.GetProperty("choices")[0].GetProperty("delta");
            if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
            {
                yield return content.GetString() ?? "";
            }
        }
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsync(
            "embeddings",
            new StringContent(
                JsonSerializer.Serialize(new { model = Options.EmbeddingModel, input = new[] { text } }),
                Encoding.UTF8, "application/json"),
            cancellationToken);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var array = payload.GetProperty("data")[0].GetProperty("embedding");
        var vector = new float[array.GetArrayLength()];
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] = array[i].GetSingle();
        }

        return vector;
    }

    private string BuildChatBody(string systemPrompt, string userText, byte[]? image, string imageMimeType, bool stream)
    {
        var userContent = image is null
            ? JsonSerializer.SerializeToElement(userText)
            : JsonSerializer.SerializeToElement(new object[]
            {
                new { type = "text", text = userText },
                new { type = "image_url", image_url = new { url = $"data:{imageMimeType};base64,{Convert.ToBase64String(image)}" } },
            });

        return JsonSerializer.Serialize(new
        {
            model = Options.Model,
            stream,
            temperature = 0,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userContent },
            },
        });
    }

}
