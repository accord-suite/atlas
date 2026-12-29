using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Accord.Inventory.Tests;

public sealed class InventoryPersistenceTests
{
    private static InventoryDbContext CreateContext()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__InventoryTest")
            ?? throw new InvalidOperationException("Set ConnectionStrings__InventoryTest to a dedicated, initialized test database.");
        var options = new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connectionString).Options;
        return new InventoryDbContext(options);
    }

    private static Node CreateNode(Guid orgUnitId) => new()
    {
        OrgUnitId = orgUnitId,
        Name = $"Test node {Guid.NewGuid():N}",
        ArchitectureLayer = ArchitectureLayer.ApplicationProcess,
        NodeKind = NodeKind.UserApplication,
        Environment = EnvironmentType.Prod,
        LifecycleStage = LifecycleStage.Active,
        CriticalityTier = CriticalityTier.Tier1MissionCritical,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task ComponentNamesAreUniqueAcrossKindsAndCanBeReusedAfterSoftDelete()
    {
        await using var db = CreateContext();
        var org = new OrgUnit { Name = "Unique name test" };
        var original = CreateNode(org.Id);
        var name = $"Unique component {Guid.NewGuid():N}";
        original.Name = name;
        var duplicate = CreateNode(org.Id);
        duplicate.Name = $"  {name.ToUpperInvariant()}  ";
        duplicate.NodeKind = NodeKind.TechComponent;
        duplicate.ArchitectureLayer = ArchitectureLayer.Technology;
        db.AddRange(org, original);
        await db.SaveChangesAsync();
        db.Nodes.Add(duplicate);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("IX_nodes_unique_active_name", postgres.ConstraintName);
        db.Entry(duplicate).State = EntityState.Detached;
        original.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        db.Nodes.Add(duplicate);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task PersistsInventoryAndIdentityRelationshipsWithRestrictedDefault()
    {
        await using var db = CreateContext();
        var org = new OrgUnit { Name = "Inventory test" };
        var user = new User { DisplayName = "Test owner" };
        var group = new Group { Name = "Test group", OrgUnitId = org.Id, CanCreateNodes = true };
        var node = CreateNode(org.Id);
        db.AddRange(org, user, group, node,
            new GroupMember { GroupId = group.Id, UserId = user.Id },
            new NodeOwner { NodeId = node.Id, UserId = user.Id, OwnerType = NodeOwnerType.Technical },
            new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Owner });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var saved = await db.Nodes.SingleAsync(item => item.Id == node.Id);
        Assert.Equal(7, saved.Id.Version);
        Assert.Equal(VisibilityTier.Restricted, saved.VisibilityTier);
        Assert.True(await db.GroupMembers.AnyAsync(item => item.GroupId == group.Id && item.UserId == user.Id));
        Assert.True(await db.NodeOwners.AnyAsync(item => item.NodeId == node.Id && item.UserId == user.Id));
        Assert.Equal(NodeAccessLevel.Owner, (await db.NodeGroupPermissions.SingleAsync(item => item.NodeId == node.Id)).AccessLevel);
    }

    [Fact]
    public async Task RejectsInvalidNodeKindsAndDeletingReferencedOrganizations()
    {
        await using var db = CreateContext();
        var org = new OrgUnit { Name = "Constraint test" };
        db.OrgUnits.Add(org);
        await db.SaveChangesAsync();
        var invalid = CreateNode(org.Id);
        invalid.ArchitectureLayer = ArchitectureLayer.Business;
        db.Nodes.Add(invalid);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.Entry(invalid).State = EntityState.Detached;
        var valid = CreateNode(org.Id);
        db.Nodes.Add(valid);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var foreignKeyError = await Assert.ThrowsAsync<PostgresException>(
            () => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM org_units WHERE id = {org.Id}"));
        Assert.True(foreignKeyError.SqlState is PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation);
        db.OrgUnits.Remove(new OrgUnit { Id = org.Id });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SoftDeleteFiltersUsersAndAllowsReusingExternalIdentity()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var original = new User { DisplayName = "Original", ExternalSubjectId = subject };
        db.Users.Add(original);
        await db.SaveChangesAsync();
        db.Users.Add(new User { DisplayName = "Duplicate", ExternalSubjectId = subject });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        original = await db.Users.SingleAsync(user => user.Id == original.Id);
        original.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        db.Users.Add(new User { DisplayName = "Replacement", ExternalSubjectId = subject });
        await db.SaveChangesAsync();
        Assert.Single(await db.Users.Where(user => user.ExternalSubjectId == subject).ToListAsync());
        Assert.Equal(2, await db.Users.IgnoreQueryFilters().CountAsync(user => user.ExternalSubjectId == subject));
    }

    [Fact]
    public async Task ConcurrentNodeUpdatesRejectStaleWrites()
    {
        await using var setup = CreateContext();
        var org = new OrgUnit { Name = "Concurrency test" };
        var node = CreateNode(org.Id);
        setup.AddRange(org, node);
        await setup.SaveChangesAsync();

        await using var first = CreateContext();
        await using var second = CreateContext();
        var firstCopy = await first.Nodes.SingleAsync(item => item.Id == node.Id);
        var secondCopy = await second.Nodes.SingleAsync(item => item.Id == node.Id);
        firstCopy.Name = "First update";
        await first.SaveChangesAsync();
        secondCopy.Name = "Stale update";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }
}
