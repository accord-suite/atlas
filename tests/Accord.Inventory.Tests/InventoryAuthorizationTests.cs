using System.Security.Claims;
using Accord.Api.Core.Services;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Accord.Inventory.Tests;

public sealed class InventoryAuthorizationTests
{
    private static InventoryDbContext CreateContext()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__InventoryTest")
            ?? throw new InvalidOperationException("Set ConnectionStrings__InventoryTest to a dedicated, initialized test database.");
        return new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connectionString).Options);
    }

    private static ClaimsPrincipal Principal(string subject, string role = "FederatedPartner") =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, subject), new Claim(ClaimTypes.Role, role)], "test"));

    private static InventoryNodeService Nodes(InventoryDbContext db) =>
        new(db, new NodeAuthorizationService(db), new InventoryMutationLock(db));

    [Fact]
    public async Task GrantsAccumulateAndRevocationsImmediatelyRemoveAccess()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Authorization test" };
        var user = new User { DisplayName = "Partner", ExternalSubjectId = subject };
        var referenceGroup = new Group { Name = "Reference", OrgUnitId = org.Id };
        var writeGroup = new Group { Name = "Write", OrgUnitId = org.Id };
        var node = NewNode(org.Id);
        db.AddRange(org, user, referenceGroup, writeGroup, node,
            new GroupMember { GroupId = referenceGroup.Id, UserId = user.Id },
            new GroupMember { GroupId = writeGroup.Id, UserId = user.Id },
            new NodeGroupPermission { NodeId = node.Id, GroupId = referenceGroup.Id, AccessLevel = NodeAccessLevel.Reference },
            new NodeGroupPermission { NodeId = node.Id, GroupId = writeGroup.Id, AccessLevel = NodeAccessLevel.Write });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var auth = new NodeAuthorizationService(db);
        var principal = Principal(subject);
        Assert.Equal(NodeAccessLevel.Write, await auth.GetAccessAsync(principal, node.Id, default));
        Assert.Equal(InventoryResultCode.Success, (await Nodes(db).RenameAsync(principal, node.Id, "Changed", default)).Code);
        Assert.Equal(InventoryResultCode.Forbidden, (await Nodes(db).SetVisibilityAsync(principal, node.Id, 1, default)).Code);

        var membership = await db.GroupMembers.SingleAsync(m => m.GroupId == writeGroup.Id && m.UserId == user.Id);
        db.GroupMembers.Remove(membership);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(NodeAccessLevel.Reference, await auth.GetAccessAsync(principal, node.Id, default));
        Assert.NotNull((await Nodes(db).GetAsync(principal, node.Id, default))?.Reference);
        Assert.Equal(InventoryResultCode.Forbidden, (await Nodes(db).RenameAsync(principal, node.Id, "Denied", default)).Code);
        var group = await db.Groups.SingleAsync(g => g.Id == referenceGroup.Id);
        group.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        Assert.Null(await auth.GetAccessAsync(principal, node.Id, default));
    }

    [Fact]
    public async Task VisibilityAndRolesRequireActiveMappedUsers()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Visibility test" };
        var user = new User { DisplayName = "Reader", ExternalSubjectId = subject };
        var restricted = NewNode(org.Id);
        var internalNode = NewNode(org.Id);
        internalNode.VisibilityTier = VisibilityTier.Internal;
        var publicNode = NewNode(org.Id);
        publicNode.VisibilityTier = VisibilityTier.Public;
        db.AddRange(org, user, restricted, internalNode, publicNode);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var auth = new NodeAuthorizationService(db);
        Assert.Null(await auth.GetAccessAsync(Principal(subject), restricted.Id, default));
        Assert.Equal(NodeAccessLevel.Read, await auth.GetAccessAsync(Principal(subject), internalNode.Id, default));
        Assert.Equal(NodeAccessLevel.Read, await auth.GetAccessAsync(Principal(subject), publicNode.Id, default));
        Assert.Equal(NodeAccessLevel.Read, await auth.GetAccessAsync(Principal(subject, "ServiceDesk"), restricted.Id, default));
        Assert.Equal(NodeAccessLevel.Read, await auth.GetAccessAsync(Principal(subject, "IncidentAdmin"), restricted.Id, default));
        Assert.Equal(NodeAccessLevel.Read, await auth.GetAccessAsync(Principal(subject, "GovernanceAdmin"), restricted.Id, default));
        Assert.Equal(NodeAccessLevel.Owner, await auth.GetAccessAsync(Principal(subject, "SystemAdmin"), restricted.Id, default));
        Assert.Null(await auth.GetAccessAsync(Principal("missing", "SystemAdmin"), restricted.Id, default));
        var savedUser = await db.Users.SingleAsync(u => u.Id == user.Id);
        savedUser.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        Assert.Null(await auth.GetAccessAsync(Principal(subject, "SystemAdmin"), restricted.Id, default));
        Assert.Null(await Nodes(db).ListAsync(Principal(subject, "SystemAdmin"), default));
    }

    [Fact]
    public async Task CreationIsScopedAndAssignsOwner()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Creation test" };
        var otherOrg = new OrgUnit { Name = "Other organization" };
        var user = new User { DisplayName = "Creator", ExternalSubjectId = subject };
        var group = new Group { Name = "Creators", OrgUnitId = org.Id, CanCreateNodes = true };
        db.AddRange(org, otherOrg, user, group, new GroupMember { GroupId = group.Id, UserId = user.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var nodes = Nodes(db);
        var principal = Principal(subject);
        var request = new CreateNodeRequest("Created", (short)NodeKind.UserApplication, org.Id,
            (short)EnvironmentType.Prod, (short)LifecycleStage.Active, (short)CriticalityTier.Tier1MissionCritical, group.Id);
        Assert.Equal(InventoryResultCode.Forbidden, (await nodes.CreateAsync(principal, request with { OrgUnitId = otherOrg.Id }, default)).Code);
        Assert.Equal(InventoryResultCode.Forbidden, (await nodes.CreateAsync(principal, request with { NodeKind = (short)NodeKind.BusinessService }, default)).Code);
        var created = await nodes.CreateAsync(principal, request, default);
        Assert.Equal(InventoryResultCode.Success, created.Code);
        Assert.Equal(NodeAccessLevel.Owner, await new NodeAuthorizationService(db).GetAccessAsync(principal, created.Id!.Value, default));
        Assert.Equal(VisibilityTier.Restricted, (await db.Nodes.SingleAsync(n => n.Id == created.Id)).VisibilityTier);
        var savedOrg = await db.OrgUnits.SingleAsync(o => o.Id == org.Id);
        savedOrg.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        Assert.Null(await new NodeAuthorizationService(db).GetAccessAsync(principal, created.Id.Value, default));
        Assert.Equal(InventoryResultCode.Forbidden, (await nodes.CreateAsync(principal, request, default)).Code);
    }

    private static Node NewNode(Guid orgId) => new()
    {
        OrgUnitId = orgId, Name = "Restricted node", ArchitectureLayer = ArchitectureLayer.ApplicationProcess,
        NodeKind = NodeKind.UserApplication, Environment = EnvironmentType.Prod, LifecycleStage = LifecycleStage.Active,
        CriticalityTier = CriticalityTier.Tier1MissionCritical, Description = "Sensitive details",
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
    };
}
