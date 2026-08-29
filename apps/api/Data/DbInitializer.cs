using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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
}
