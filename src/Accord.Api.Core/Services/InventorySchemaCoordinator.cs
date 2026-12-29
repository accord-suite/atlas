using Accord.Infrastructure;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accord.Api.Core.Services;

public enum InventorySchemaState { Current, UpdateRequired, Updating, Incompatible }

public sealed record InventorySchemaStatus(InventorySchemaState State, IReadOnlyList<string> PendingMigrations);

public sealed class InventorySchemaLease(NpgsqlConnection connection) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        try
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock_shared(617238203)", connection);
            await command.ExecuteNonQueryAsync();
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }
}

public class InventorySchemaCoordinator(string connectionString)
{
    private readonly string _coordinationConnectionString = CoordinationConnectionString(connectionString);

    public virtual async Task<(InventorySchemaStatus Status, InventorySchemaLease? Lease)> TryEnterAsync(
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_coordinationConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock_shared(617238203)", connection);
            if (!(bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                await connection.DisposeAsync();
                return (new(InventorySchemaState.Updating, []), null);
            }

            var lease = new InventorySchemaLease(connection);
            try
            {
                var status = await ReadStatusAsync(connection, cancellationToken);
                if (status.State == InventorySchemaState.Current) return (status, lease);
                await lease.DisposeAsync();
                return (status, null);
            }
            catch
            {
                await lease.DisposeAsync();
                throw;
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public virtual async Task<InventorySchemaStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var (status, lease) = await TryEnterAsync(cancellationToken);
        if (lease is not null) await lease.DisposeAsync();
        return status;
    }

    internal static async Task<InventorySchemaStatus> ReadStatusAsync(
        NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connection).Options;
        await using var db = new InventoryDbContext(options);
        var known = db.Database.GetMigrations().ToArray();
        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        if (applied.Length > known.Length || !applied.SequenceEqual(known.Take(applied.Length)))
            return new(InventorySchemaState.Incompatible, []);
        var pending = known.Skip(applied.Length).ToList();
        if (await HasDemoMigrationHistoryAsync(connection, cancellationToken))
        {
            var demoOptions = new DbContextOptionsBuilder<DemoDbContext>()
                .UseNpgsql(connection, builder => builder.MigrationsHistoryTable("__EFDemoMigrationsHistory")).Options;
            await using var demo = new DemoDbContext(demoOptions);
            var demoKnown = demo.Database.GetMigrations().ToArray();
            var demoApplied = (await demo.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
            if (demoApplied.Length > demoKnown.Length || !demoApplied.SequenceEqual(demoKnown.Take(demoApplied.Length)))
                return new(InventorySchemaState.Incompatible, []);
            pending.AddRange(demoKnown.Skip(demoApplied.Length));
        }
        return new(pending.Count == 0 ? InventorySchemaState.Current : InventorySchemaState.UpdateRequired, pending);
    }

    internal static async Task<bool> HasDemoMigrationHistoryAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = current_schema() AND c.relname = '__EFDemoMigrationsHistory' AND c.relkind IN ('r', 'p')
            )
            """, connection);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static string CoordinationConnectionString(string value)
    {
        var builder = new NpgsqlConnectionStringBuilder(value) { Multiplexing = false };
        builder.ApplicationName = builder.ApplicationName == "Accord.SchemaCoordinator"
            ? "Accord.SchemaCoordinator.Guard" : "Accord.SchemaCoordinator";
        return builder.ConnectionString;
    }
}
