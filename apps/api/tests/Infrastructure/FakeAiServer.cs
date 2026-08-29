using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PersonalHealthRecords.Api.Tests.Infrastructure;

/// <summary>
/// A minimal OpenAI-compatible server (chat/completions + embeddings) used to test the AI
/// boundary without a real provider. Responses are scripted per test.
/// </summary>
public sealed class FakeAiServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    public FakeAiServer()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();

        _app.MapPost("/v1/chat/completions", async (HttpContext context) =>
        {
            LastChatRequestBody = await new StreamReader(context.Request.Body).ReadToEndAsync(context.RequestAborted);
            ChatCalls++;
            var response = ChatResponse
                ?? """{"choices":[{"message":{"content":"{\"candidates\":[]}"}}]}""";
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(response, context.RequestAborted);
        });

        _app.MapPost("/v1/embeddings", async (HttpContext context) =>
        {
            var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            LastEmbeddingRequestBody = body.RootElement.GetRawText();
            EmbeddingCalls++;
            var text = body.RootElement.GetProperty("input")[0].GetString() ?? "";
            var vector = EmbeddingFor is not null ? EmbeddingFor(text) : new[] { 0.1f, 0.2f, 0.3f };
            await context.Response.WriteAsJsonAsync(new
            {
                data = new[] { new { embedding = vector } },
            }, context.RequestAborted);
        });
    }

    /// <summary>The raw JSON the next chat completion returns; reset per test.</summary>
    public string? ChatResponse { get; set; }

    /// <summary>
    /// Optional per-text embedding function. Tests use it to make retrieval deterministic,
    /// e.g. returning [1,0,0] for texts containing a marker and [0,1,0] otherwise.
    /// </summary>
    public Func<string, float[]>? EmbeddingFor { get; set; }

    public string? LastChatRequestBody { get; private set; }

    public string? LastEmbeddingRequestBody { get; private set; }

    public int ChatCalls { get; private set; }

    public int EmbeddingCalls { get; private set; }

    public string BaseUrl { get; private set; } = string.Empty;

    public async Task StartAsync()
    {
        await _app.StartAsync();
        var addresses = _app.Services
            .GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses;
        BaseUrl = addresses.First().Replace("[::]", "127.0.0.1") + "/v1";
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
