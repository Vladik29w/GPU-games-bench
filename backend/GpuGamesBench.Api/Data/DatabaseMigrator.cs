using Microsoft.EntityFrameworkCore;

namespace GpuGamesBench.Api.Data;

public static class DatabaseMigrator
{
    public static async Task MigrateAsync(
        IServiceProvider services,
        ILogger logger,
        bool tolerateConnectionErrors = false,
        CancellationToken ct = default)
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await db.Database.MigrateAsync(ct);
        }
        catch (Exception ex) when (tolerateConnectionErrors && ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "Database migration skipped because PostgreSQL is unavailable or failed to initialize.");
        }
    }
}
