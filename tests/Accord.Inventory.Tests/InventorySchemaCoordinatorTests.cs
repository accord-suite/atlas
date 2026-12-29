using Accord.Api.Core.Services;
using Accord.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Accord.Inventory.Tests;

[Collection("Dispatch worker")]
public sealed class InventorySchemaCoordinatorTests
{
    private static string ConnectionString => Environment.GetEnvironmentVariable("ConnectionStrings__InventoryTest")
        ?? throw new InvalidOperationException("Set ConnectionStrings__InventoryTest to a dedicated test database.");

    [Fact]
    public async Task MigrationRequiresMatchingTargetAndExclusiveAccess()
    {
        var schemas = new InventorySchemaCoordinator(ConnectionString);
        var service = new InventoryMigrationService(ConnectionString, ConnectionString, true,
            NullLogger<InventoryMigrationService>.Instance);
        var (status, lease) = await schemas.TryEnterAsync(default);
        Assert.Equal(InventorySchemaState.Current, status.State);
        Assert.NotNull(lease);
        await using (lease)
            Assert.Equal(InventoryUpdateResult.Busy, await service.UpdateAsync("test admin", default));
        Assert.Equal(InventoryUpdateResult.Success, await service.UpdateAsync("test admin", default));

        var differentSchema = new NpgsqlConnectionStringBuilder(ConnectionString) { SearchPath = "pg_catalog" };
        var wrongTarget = new InventoryMigrationService(ConnectionString, differentSchema.ConnectionString, true,
            NullLogger<InventoryMigrationService>.Instance);
        Assert.Equal(InventoryUpdateResult.InvalidTarget, await wrongTarget.UpdateAsync("test admin", default));

        var disabled = new InventoryMigrationService(ConnectionString, ConnectionString, false,
            NullLogger<InventoryMigrationService>.Instance);
        Assert.Equal(InventoryUpdateResult.Disabled, await disabled.UpdateAsync("test admin", default));
    }

    [Fact]
    public async Task ExclusiveMigrationLockBlocksNormalOperations()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(617238203)", connection);
        await command.ExecuteNonQueryAsync();
        try
        {
            var (status, lease) = await new InventorySchemaCoordinator(ConnectionString).TryEnterAsync(default);
            Assert.Equal(InventorySchemaState.Updating, status.State);
            Assert.Null(lease);
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(617238203)", connection);
            await unlock.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task GuardDoesNotExhaustTheApplicationConnectionPool()
    {
        var limited = new NpgsqlConnectionStringBuilder(ConnectionString) { MaxPoolSize = 1 };
        var (status, lease) = await new InventorySchemaCoordinator(limited.ConnectionString).TryEnterAsync(default);
        Assert.Equal(InventorySchemaState.Current, status.State);
        Assert.NotNull(lease);
        await using (lease)
        {
            await using var applicationConnection = new NpgsqlConnection(limited.ConnectionString);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await applicationConnection.OpenAsync(timeout.Token);
        }
    }

    [Fact]
    public async Task BackgroundWorkersDoNotStartWorkWhenAnUpdateIsRequired()
    {
        var dispatchSchemas = new PausedCoordinator(ConnectionString);
        var scheduledSchemas = new PausedCoordinator(ConnectionString);
        var scopes = new CountingScopeFactory();
        using var dispatch = new DispatchBackgroundService(scopes, dispatchSchemas,
            Options.Create(new DispatchWorkerOptions { PollIntervalSeconds = 1 }),
            NullLogger<DispatchBackgroundService>.Instance);
        using var scheduled = new ScheduledOutageBackgroundService(scopes, scheduledSchemas,
            Options.Create(new ScheduledOutageOptions { PollIntervalSeconds = 1 }),
            NullLogger<ScheduledOutageBackgroundService>.Instance);
        await dispatch.StartAsync(default);
        await scheduled.StartAsync(default);
        await Task.WhenAll(dispatchSchemas.Checked.Task, scheduledSchemas.Checked.Task).WaitAsync(TimeSpan.FromSeconds(5));
        await dispatch.StopAsync(default);
        await scheduled.StopAsync(default);
        Assert.Equal(0, scopes.Count);
    }

    private sealed class PausedCoordinator(string connectionString) : InventorySchemaCoordinator(connectionString)
    {
        public TaskCompletionSource Checked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<(InventorySchemaStatus Status, InventorySchemaLease? Lease)> TryEnterAsync(CancellationToken cancellationToken)
        {
            Checked.TrySetResult();
            return Task.FromResult<(InventorySchemaStatus, InventorySchemaLease?)>(
                (new(InventorySchemaState.UpdateRequired, ["pending"]), null));
        }
    }

    private sealed class CountingScopeFactory : IServiceScopeFactory
    {
        public int Count { get; private set; }
        public IServiceScope CreateScope()
        {
            Count++;
            throw new InvalidOperationException("The worker must not start work while an update is required.");
        }
    }
}
