using Accord.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Accord.Api;

public sealed class DemoReadinessCheck(DemoDbContext db, ILogger<DemoReadinessCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(cancellationToken))
            {
                logger.LogWarning("Demo database connectivity check failed.");
                return HealthCheckResult.Unhealthy("Demo database is unavailable.");
            }

            var version = await db.Database.SqlQueryRaw<int>(
                "SELECT version AS \"Value\" FROM demo_schema_version WHERE id = 1")
                .SingleOrDefaultAsync(cancellationToken);
            if (version != 5)
            {
                logger.LogWarning("Demo database schema version {Version} does not match expected version 5.", version);
                return HealthCheckResult.Unhealthy("Demo database schema is not current.");
            }

            var hasDatabase = await db.Nodes.AnyAsync(node => node.IsDatabase, cancellationToken);
            var hasSettings = await db.Settings.AnyAsync(settings => settings.Id == 1, cancellationToken);
            _ = await db.Dependencies.AnyAsync(cancellationToken);
            _ = await db.Outages.AnyAsync(cancellationToken);
            _ = await db.NodeGroupPermissions.AnyAsync(cancellationToken);
            _ = await db.IncidentUpdates.AnyAsync(cancellationToken);
            if (!hasDatabase || !hasSettings)
            {
                logger.LogWarning("Demo database seed records are missing.");
                return HealthCheckResult.Unhealthy("Demo database seed records are missing.");
            }

            return HealthCheckResult.Healthy();
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Demo database readiness check failed.");
            return HealthCheckResult.Unhealthy("Demo database is unavailable or not initialized.");
        }
        catch (TimeoutException exception)
        {
            logger.LogError(exception, "Demo database readiness check timed out.");
            return HealthCheckResult.Unhealthy("Demo database readiness check timed out.");
        }
    }
}
