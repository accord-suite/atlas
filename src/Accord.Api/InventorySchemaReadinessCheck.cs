using Accord.Api.Core.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Accord.Api;

public sealed class InventorySchemaReadinessCheck(
    InventorySchemaCoordinator schemas, ILogger<InventorySchemaReadinessCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var status = await schemas.GetStatusAsync(cancellationToken);
            return status.State == InventorySchemaState.Current
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy($"Inventory schema state: {status.State}.");
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Inventory schema readiness check failed.");
            return HealthCheckResult.Unhealthy("Inventory database is unavailable.");
        }
        catch (TimeoutException exception)
        {
            logger.LogError(exception, "Inventory schema readiness check timed out.");
            return HealthCheckResult.Unhealthy("Inventory database is unavailable.");
        }
    }
}
