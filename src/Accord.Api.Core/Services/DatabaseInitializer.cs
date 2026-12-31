using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Accord.Api.Core.Services;

public sealed class DatabaseInitializer(ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeEmptyDatabaseAsync(string connectionString, string orgUnitName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orgUnitName) || orgUnitName.Trim().Length > 200)
            throw new InvalidOperationException("Set DatabaseBootstrap:OrgUnitName to a nonempty org unit name of at most 200 characters.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var acquireLock = new NpgsqlCommand("SELECT pg_advisory_xact_lock(617238203)", connection, transaction))
            await acquireLock.ExecuteNonQueryAsync(cancellationToken);

        await using (var existingObjects = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = current_schema() AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
            )
            OR EXISTS (
                SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                WHERE n.nspname = current_schema()
            )
            OR EXISTS (
                SELECT 1 FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
                WHERE n.nspname = current_schema() AND t.typtype IN ('e', 'd', 'c', 'r', 'm')
            )
            """, connection, transaction))
        {
            if ((bool)(await existingObjects.ExecuteScalarAsync(cancellationToken))!)
            {
                logger.LogInformation("Existing database objects found; initialization is skipped.");
                await transaction.CommitAsync(cancellationToken);
                return;
            }
        }

        var options = new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connection).Options;
        await using var db = new InventoryDbContext(options);
        await db.Database.UseTransactionAsync(transaction, cancellationToken);
        // Avoid Npgsql's missing-history probe aborting the shared PostgreSQL transaction.
        await db.Database.ExecuteSqlRawAsync(db.GetService<IHistoryRepository>().GetCreateIfNotExistsScript(), cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        db.OrgUnits.Add(new OrgUnit { Name = orgUnitName.Trim() });
        db.Users.AddRange(
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000005"), DisplayName = "Impersonated IT analyst", ExternalSubjectId = "analyst" },
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000001"), DisplayName = "Impersonated system administrator", ExternalSubjectId = "admin" },
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000002"), DisplayName = "Impersonated incident administrator", ExternalSubjectId = "incident" },
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000003"), DisplayName = "Impersonated service desk", ExternalSubjectId = "desk" },
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000004"), DisplayName = "Impersonated federated partner",
                ExternalSubjectId = "partner", Email = "partner@example.test", PartnerOutageAlerts = true });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Initialized an empty database with an org unit and impersonation identities.");
    }
}
