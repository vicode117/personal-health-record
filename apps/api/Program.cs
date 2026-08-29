using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using PersonalHealthRecords.Api.Common;
using PersonalHealthRecords.Api.Data;
using PersonalHealthRecords.Api.Domain;
using PersonalHealthRecords.Api.Features.Ai;
using PersonalHealthRecords.Api.Features.Ask;
using PersonalHealthRecords.Api.Features.Audit;
using PersonalHealthRecords.Api.Features.Auth;
using PersonalHealthRecords.Api.Features.Documents;
using PersonalHealthRecords.Api.Features.HealthData;
using PersonalHealthRecords.Api.Features.Records;
using PersonalHealthRecords.Api.Storage;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Host=localhost;Port=5432;Database=personal_health_records;Username=phr;Password=phr";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()).UseSnakeCaseNamingConvention());

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "phr_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsProduction()
            ? CookieSecurePolicy.Always
            : CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
        // API consumers must receive status codes, never redirects to a login page.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddScoped<IAuditService, AuditService>();

// AI boundary: a single OpenAI-compatible client behind IAiClient (spec §21).
// Disabled until Ai__BaseUrl and Ai__ApiKey are configured.
var aiOptions = builder.Configuration.GetSection("Ai").Get<AiOptions>() ?? new AiOptions();
builder.Services.AddSingleton(aiOptions);
builder.Services.AddScoped<ExtractionService>();
builder.Services.AddScoped<AskService>();
builder.Services.AddHttpClient<IAiClient, AiClient>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<AiOptions>();
    client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
    if (!string.IsNullOrWhiteSpace(options.ApiKey))
    {
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.ApiKey);
    }

    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

// Uploaded originals are immutable blobs addressed by generated keys only.
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection("Storage"));
builder.Services.AddSingleton<IBlobStorage, LocalBlobStorage>();
// The SPA is cookie-based with SameSite=Strict and a CORS allowlist; multipart uploads
// come from fetch, not cross-site form posts, so per-endpoint antiforgery is not needed.
builder.Services.AddAntiforgery();

var corsOrigin = builder.Configuration["Cors:Origin"] ?? "http://localhost:5173";
builder.Services.AddCors(options => options.AddPolicy("web", policy => policy
    .WithOrigins(corsOrigin)
    .AllowCredentials()
    .AllowAnyHeader()
    .AllowAnyMethod()));

var loginPermitLimit = builder.Configuration.GetValue("RateLimiting:LoginPermitLimit", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = loginPermitLimit,
            Window = TimeSpan.FromMinutes(1),
        }));
});

builder.Services.AddOpenApi(options =>
{
    // .NET emits int32 schemas as ["integer","string"]; keep the contract strictly numeric
    // so the generated TypeScript client gets plain number types.
    options.AddSchemaTransformer((schema, context, cancellationToken) =>
    {
        if (schema.Type.HasValue
            && schema.Type.Value.HasFlag(JsonSchemaType.String)
            && (schema.Type.Value.HasFlag(JsonSchemaType.Integer) || schema.Type.Value.HasFlag(JsonSchemaType.Number)))
        {
            schema.Type = schema.Type.Value & ~JsonSchemaType.String;
            schema.Pattern = null;
        }

        return Task.CompletedTask;
    });
});
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();
// Production images ship the SPA in ./wwwroot; in development the SPA runs on Vite.
var spaRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
if (Directory.Exists(spaRoot))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
app.UseCors("web");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();

app.MapAuthEndpoints();
app.MapRecordsEndpoints();
app.MapTagsEndpoints();
app.MapDocumentsEndpoints();
app.MapExtractionEndpoints();
app.MapAskEndpoints();
app.MapLabResultEndpoints();
app.MapMedicationEndpoints();
app.MapConditionEndpoints();
app.MapAllergyEndpoints();

app.MapGet("/healthz", async (AppDbContext db, CancellationToken ct) =>
        await db.Database.CanConnectAsync(ct)
            ? Results.Ok(new { status = "ok" })
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous()
    .WithTags("Health");

await DbInitializer.InitializeAsync(app.Services, app.Environment, app.Logger);

if (Directory.Exists(spaRoot))
{
    // Unknown /api routes must stay API 404s; everything else falls back to the SPA.
    app.Map("/api/{**slug}", () => Results.NotFound());
    app.MapFallbackToFile("index.html");
}

app.Run();

public partial class Program;
