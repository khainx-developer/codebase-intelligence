using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Infrastructure.Persistence;

public static class DatabaseMigrations
{
    // The API and the Worker can start together; a session advisory lock stops them applying the same migration twice.
    private const long MigrationLockKey = 7_342_019;

    public static async Task MigrateOnStartupAsync(
        this IServiceProvider services,
        IConfiguration configuration,
        CancellationToken ct)
    {
        if (!configuration.GetValue("Database:MigrateOnStartup", true))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(DatabaseMigrations).FullName!);

        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(ct);
        try
        {
            await ExecuteScalarAsync(connection, $"SELECT pg_advisory_lock({MigrationLockKey})", ct);
            try
            {
                if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
                {
                    logger.LogInformation("Applying pending database migrations on startup");
                    await db.Database.MigrateAsync(ct);
                }
            }
            finally
            {
                await ExecuteScalarAsync(connection, $"SELECT pg_advisory_unlock({MigrationLockKey})", CancellationToken.None);
            }
        }
        finally
        {
            await connection.CloseAsync();
        }
    }

    private static async Task ExecuteScalarAsync(System.Data.Common.DbConnection connection, string sql, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteScalarAsync(ct);
    }
}
