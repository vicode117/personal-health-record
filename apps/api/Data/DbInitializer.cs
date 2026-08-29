using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalHealthRecords.Api.Domain;

namespace PersonalHealthRecords.Api.Data;

public static class DbInitializer
{
    /// <summary>
    /// Applies migrations and provisions the single configured user.
    /// In Development an unset password falls back to "changeme"; in Production it must be configured.
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await EnsureVectorExtensionAsync(db, logger);
        await db.Database.MigrateAsync();

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var username = configuration["Auth:Username"] ?? "admin";
        var password = configuration["Auth:Password"];

        if (string.IsNullOrWhiteSpace(password))
        {
            if (environment.IsProduction())
            {
                throw new InvalidOperationException(
                    "Auth:Password is required in production. Configure it via the PHR_AUTH_PASSWORD environment variable (Auth__Password).");
            }

            password = "changeme";
            logger.LogWarning(
                "Auth:Password is not configured; using the default development password. Set PHR_AUTH_PASSWORD before real use.");
        }

        if (await db.Users.AnyAsync(u => u.Username == username))
        {
            return;
        }

        var user = new AppUser { Username = username, PasswordHash = string.Empty, CreatedAt = DateTimeOffset.UtcNow };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        logger.LogInformation("Provisioned user {Username}", username);
    }

    /// <summary>
    /// Creates the pgvector extension before Npgsql builds its datatype cache; afterwards
    /// 'vector' columns cannot be written until the pool restarts. Harmless on plain
    /// PostgreSQL images (the migration's CREATE EXTENSION then surfaces a clear error).
    /// </summary>
    private static async Task EnsureVectorExtensionAsync(AppDbContext db, ILogger logger)
    {
        try
        {
            await using var connection = new NpgsqlConnection(db.Database.GetConnectionString());
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector;", connection);
            await command.ExecuteNonQueryAsync();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not create the vector extension; semantic search will not work.");
        }
    }
}
