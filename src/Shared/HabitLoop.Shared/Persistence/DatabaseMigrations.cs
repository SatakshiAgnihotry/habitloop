using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HabitLoop.Shared.Persistence;

public static class DatabaseMigrations
{
    /// <summary>
    /// Applies EF Core migrations at startup (config <c>Database:MigrateOnStartup</c>, default true).
    /// Retries while Postgres is still starting. EF Core takes a database lock while migrating,
    /// so several tasks starting at once on ECS do not clash.
    /// Non-relational providers (the InMemory provider in tests) just create the schema.
    /// </summary>
    public static async Task MigrateDatabaseAsync<TContext>(this WebApplication app, int maxAttempts = 10)
        where TContext : DbContext
    {
        if (!app.Configuration.GetValue("Database:MigrateOnStartup", true))
            return;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseMigrations");

        if (!db.Database.IsRelational())
        {
            await db.Database.EnsureCreatedAsync();
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.MigrateAsync();
                logger.LogInformation("Database migrations applied for {DbContext}", typeof(TContext).Name);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning("Database not ready for {DbContext} (attempt {Attempt}/{Max}): {Error}",
                    typeof(TContext).Name, attempt, maxAttempts, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }
}
