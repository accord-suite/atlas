using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Accord.Api.Core.Services;

public sealed class DemoDatabaseInitializer(ILogger<DemoDatabaseInitializer> logger)
{
    public async Task InitializeEmptyDatabaseAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var acquireLock = new NpgsqlCommand("SELECT pg_advisory_xact_lock(617238203)", connection, transaction))
            await acquireLock.ExecuteNonQueryAsync(cancellationToken);

        await using (var existingObjects = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT 1 FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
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
                logger.LogInformation("Existing database objects found; demo initialization is skipped.");
                await transaction.CommitAsync(cancellationToken);
                return;
            }
        }

        var demoOptions = new DbContextOptionsBuilder<DemoDbContext>()
            .UseNpgsql(connection, options => options.MigrationsHistoryTable("__EFDemoMigrationsHistory"))
            .Options;
        var inventoryOptions = new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connection).Options;
        await using var demo = new DemoDbContext(demoOptions);
        await using var inventory = new InventoryDbContext(inventoryOptions);
        await demo.Database.UseTransactionAsync(transaction, cancellationToken);
        // Avoid Npgsql's missing-history probe aborting the shared PostgreSQL transaction.
        await demo.Database.ExecuteSqlRawAsync(demo.GetService<IHistoryRepository>().GetCreateIfNotExistsScript(), cancellationToken);
        await demo.Database.MigrateAsync(cancellationToken);
        await inventory.Database.UseTransactionAsync(transaction, cancellationToken);
        await inventory.Database.ExecuteSqlRawAsync(inventory.GetService<IHistoryRepository>().GetCreateIfNotExistsScript(), cancellationToken);
        await inventory.Database.MigrateAsync(cancellationToken);
        await SeedDemoAsync(demo, cancellationToken);
        await SeedInventoryAsync(inventory, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Initialized an empty database with fictional demo data.");
    }

    private static async Task SeedDemoAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        var database = Guid.Parse("01900000-0000-7000-8000-000000000001");
        var portal = Guid.Parse("01900000-0000-7000-8000-000000000002");
        var catalogue = Guid.Parse("01900000-0000-7000-8000-000000000003");
        var services = Guid.Parse("01900000-0000-7000-8000-000000000004");
        db.Nodes.AddRange(
            new DemoNode { Id = database, Name = "Demo database", Kind = "TechComponent", Layer = 1, IsDatabase = true },
            new DemoNode { Id = portal, Name = "Student portal", Kind = "UserApplication", Layer = 2 },
            new DemoNode { Id = catalogue, Name = "Course catalogue", Kind = "UserApplication", Layer = 2 },
            new DemoNode { Id = services, Name = "Student services", Kind = "BusinessService", Layer = 3 });
        db.Settings.Add(new DemoSettings { Id = 1 });
        db.SchemaVersions.Add(new DemoSchemaVersion { Id = 1, Version = 5 });
        await db.SaveChangesAsync(cancellationToken);
        db.Dependencies.AddRange(
            new DemoDependency { SourceId = database, TargetId = portal, Severity = "Hard" },
            new DemoDependency { SourceId = database, TargetId = catalogue, Severity = "Soft" },
            new DemoDependency { SourceId = portal, TargetId = services, Severity = "Hard" });
        db.NodeGroupPermissions.AddRange(new[] { database, portal, catalogue, services }
            .Select(id => new DemoNodeGroupPermission { NodeId = id, GroupKey = "partners", AccessLevel = 1 }));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedInventoryAsync(InventoryDbContext db, CancellationToken cancellationToken)
    {
        var faculty = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var otherFaculty = Guid.Parse("10000000-0000-0000-0000-000000000002");
        var admin = Guid.Parse("20000000-0000-0000-0000-000000000001");
        var partner = Guid.Parse("20000000-0000-0000-0000-000000000004");
        var creators = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var readers = Guid.Parse("30000000-0000-0000-0000-000000000002");
        var restricted = Guid.Parse("40000000-0000-0000-0000-000000000001");
        var internalNode = Guid.Parse("40000000-0000-0000-0000-000000000002");
        var publicNode = Guid.Parse("40000000-0000-0000-0000-000000000003");
        db.OrgUnits.AddRange(new OrgUnit { Id = faculty, Name = "Demo faculty" },
            new OrgUnit { Id = otherFaculty, Name = "Other demo faculty" });
        db.Users.AddRange(
            new User { Id = admin, DisplayName = "Demo administrator", ExternalSubjectId = "admin", Email = "admin@example.test" },
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000002"), DisplayName = "Demo incident administrator", ExternalSubjectId = "incident", Email = "incident@example.test" },
            new User { Id = Guid.Parse("20000000-0000-0000-0000-000000000003"), DisplayName = "Demo service desk", ExternalSubjectId = "desk", Email = "desk@example.test" },
            new User { Id = partner, DisplayName = "Demo partner", ExternalSubjectId = "partner", Email = "partner@example.test" });
        await db.SaveChangesAsync(cancellationToken);
        db.Groups.AddRange(
            new Group { Id = creators, OrgUnitId = faculty, Name = "Demo creators", CanCreateNodes = true },
            new Group { Id = readers, OrgUnitId = faculty, Name = "Demo readers" },
            new Group { Id = Guid.Parse("30000000-0000-0000-0000-000000000003"), OrgUnitId = otherFaculty, Name = "Other creators", CanCreateNodes = true });
        var now = DateTimeOffset.UtcNow;
        db.Nodes.AddRange(
            DemoNode(restricted, faculty, "Demo restricted application", "Private demo details", VisibilityTier.Restricted, now),
            DemoNode(internalNode, faculty, "Demo internal application", "Internal demo details", VisibilityTier.Internal, now),
            DemoNode(publicNode, faculty, "Demo public application", "Public demo details", VisibilityTier.Public, now));
        await db.SaveChangesAsync(cancellationToken);
        db.GroupMembers.AddRange(new GroupMember { GroupId = creators, UserId = partner },
            new GroupMember { GroupId = readers, UserId = partner });
        db.NodeGroupPermissions.AddRange(
            new NodeGroupPermission { NodeId = restricted, GroupId = creators, AccessLevel = NodeAccessLevel.Reference },
            new NodeGroupPermission { NodeId = restricted, GroupId = readers, AccessLevel = NodeAccessLevel.Write });
        db.NodeOwners.Add(new NodeOwner { NodeId = internalNode, UserId = admin, OwnerType = NodeOwnerType.Technical });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Node DemoNode(Guid id, Guid orgUnitId, string name, string description, VisibilityTier visibility, DateTimeOffset now) =>
        new()
        {
            Id = id, OrgUnitId = orgUnitId, Name = name, Description = description,
            ArchitectureLayer = ArchitectureLayer.ApplicationProcess, NodeKind = NodeKind.UserApplication,
            Environment = EnvironmentType.Prod, LifecycleStage = LifecycleStage.Active,
            CriticalityTier = CriticalityTier.Tier1MissionCritical, VisibilityTier = visibility,
            CreatedAt = now, UpdatedAt = now
        };
}
