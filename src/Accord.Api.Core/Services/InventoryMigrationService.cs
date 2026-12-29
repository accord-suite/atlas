using Accord.Infrastructure;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Accord.Api.Core.Services;

public enum InventoryUpdateResult { Success, Disabled, InvalidTarget, Busy, Incompatible, Failed }

public class InventoryMigrationService(
    string inventoryConnectionString,
    string? migrationConnectionString,
    bool enabled,
    ILogger<InventoryMigrationService> logger)
{
    public bool IsEnabled => enabled && !string.IsNullOrWhiteSpace(migrationConnectionString);

    public virtual async Task<InventoryUpdateResult> UpdateAsync(string actor, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return InventoryUpdateResult.Disabled;
        try
        {
            var runtime = new NpgsqlConnectionStringBuilder(inventoryConnectionString);
            var migration = new NpgsqlConnectionStringBuilder(migrationConnectionString) { Multiplexing = false };
            if (!string.Equals(runtime.Host, migration.Host, StringComparison.OrdinalIgnoreCase) ||
                runtime.Port != migration.Port || !string.Equals(runtime.Database, migration.Database, StringComparison.Ordinal))
                return InventoryUpdateResult.InvalidTarget;

            await using var connection = new NpgsqlConnection(migration.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var runtimeConnection = new NpgsqlConnection(inventoryConnectionString);
            await runtimeConnection.OpenAsync(cancellationToken);
            var runtimeTarget = await ReadTargetAsync(runtimeConnection, cancellationToken);
            var migrationTarget = await ReadTargetAsync(connection, cancellationToken);
            if (runtimeTarget.Database != migrationTarget.Database || runtimeTarget.Schema != migrationTarget.Schema ||
                runtimeTarget.Address != migrationTarget.Address || runtimeTarget.Port != migrationTarget.Port ||
                !runtimeTarget.SearchPath.SequenceEqual(migrationTarget.SearchPath))
                return InventoryUpdateResult.InvalidTarget;
            await using var lockCommand = new NpgsqlCommand("SELECT pg_try_advisory_lock(617238203)", connection);
            if (!(bool)(await lockCommand.ExecuteScalarAsync(cancellationToken))!) return InventoryUpdateResult.Busy;
            try
            {
                var status = await InventorySchemaCoordinator.ReadStatusAsync(connection, cancellationToken);
                if (status.State == InventorySchemaState.Incompatible) return InventoryUpdateResult.Incompatible;
                if (status.State == InventorySchemaState.Current) return InventoryUpdateResult.Success;
                logger.LogWarning("Demo administrator {Actor} started {Count} database migrations after attesting to a backup.",
                    actor, status.PendingMigrations.Count);
                if (await InventorySchemaCoordinator.HasDemoMigrationHistoryAsync(connection, cancellationToken))
                {
                    var demoOptions = new DbContextOptionsBuilder<DemoDbContext>()
                        .UseNpgsql(connection, builder => builder.MigrationsHistoryTable("__EFDemoMigrationsHistory")).Options;
                    await using var demo = new DemoDbContext(demoOptions);
                    await demo.Database.MigrateAsync(cancellationToken);
                }
                var options = new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connection).Options;
                await using var db = new InventoryDbContext(options);
                await db.Database.MigrateAsync(cancellationToken);
                var result = await InventorySchemaCoordinator.ReadStatusAsync(connection, cancellationToken);
                if (result.State != InventorySchemaState.Current)
                {
                    logger.LogError("Inventory schema remains {State} after the migration attempt.", result.State);
                    return InventoryUpdateResult.Failed;
                }
                logger.LogWarning("Inventory migrations completed for demo administrator {Actor}.", actor);
                return InventoryUpdateResult.Success;
            }
            finally
            {
                await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(617238203)", connection);
                await unlock.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Inventory migration failed for demo administrator {Actor}.", actor);
            return InventoryUpdateResult.Failed;
        }
        catch (TimeoutException exception)
        {
            logger.LogError(exception, "Inventory migration timed out for demo administrator {Actor}.", actor);
            return InventoryUpdateResult.Failed;
        }
        catch (ArgumentException exception)
        {
            logger.LogError(exception, "Inventory migration connection configuration is invalid.");
            return InventoryUpdateResult.InvalidTarget;
        }
        catch (InvalidOperationException exception)
        {
            logger.LogError(exception, "Inventory migration could not be completed for demo administrator {Actor}.", actor);
            return InventoryUpdateResult.Failed;
        }
    }

    private static async Task<(string Database, string Schema, string[] SearchPath, string Address, int Port)> ReadTargetAsync(
        NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT current_database(), coalesce(current_schema(), ''), current_schemas(false),
                   coalesce(inet_server_addr()::text, ''), coalesce(inet_server_port(), 0)
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("Database target query returned no result.");
        return (reader.GetString(0), reader.GetString(1), reader.GetFieldValue<string[]>(2),
            reader.GetString(3), reader.GetInt32(4));
    }
}
