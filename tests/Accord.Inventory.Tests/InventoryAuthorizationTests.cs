using System.Security.Claims;
using System.Text.Json;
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
        new(db, new NodeAuthorizationService(db), new InventoryMutationLock(db),
            new InventoryAuditService(db, new NodeAuthorizationService(db)),
            new InventoryProfileService(db, new NodeAuthorizationService(db), new InventoryMutationLock(db),
                new InventoryAuditService(db, new NodeAuthorizationService(db))),
            new InventoryTaxonomyService(db, new NodeAuthorizationService(db), new InventoryMutationLock(db),
                new InventoryAuditService(db, new NodeAuthorizationService(db))));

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

    [Fact]
    public async Task EditingAndRetirementEnforceAccessAndVersion()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var adminSubject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Workflow test" };
        var writer = new User { DisplayName = "Writer", ExternalSubjectId = subject };
        var admin = new User { DisplayName = "Admin", ExternalSubjectId = adminSubject };
        var group = new Group { Name = "Writers", OrgUnitId = org.Id };
        var node = NewNode(org.Id);
        db.AddRange(org, writer, admin, group, node,
            new GroupMember { GroupId = group.Id, UserId = writer.Id },
            new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Write });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var nodes = Nodes(db);
        var principal = Principal(subject);
        var detail = (await nodes.GetAsync(principal, node.Id, default))!.Details!;
        var request = new UpdateNodeRequest(detail.RowVersion, "Edited", 2, 1, 2, "Public name",
            "Description", null, null, null, null, [new(writer.Id, 1), new(admin.Id, 2)]);
        Assert.Equal(InventoryResultCode.Forbidden, (await nodes.UpdateAsync(principal, node.Id,
            request with { LifecycleStage = 3 }, default)).Code);
        Assert.Equal(InventoryResultCode.Forbidden, (await nodes.RetireAsync(principal, node.Id,
            new(detail.RowVersion), default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await nodes.UpdateAsync(principal, node.Id, request, default)).Code);
        Assert.Equal(InventoryResultCode.Conflict, (await nodes.UpdateAsync(principal, node.Id, request, default)).Code);
        db.ChangeTracker.Clear();
        var edited = (await nodes.GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal("Edited", edited.Name);
        Assert.Equal("Staging", edited.Environment);
        Assert.Equal(2, edited.Owners.Count);
        var administrator = Principal(adminSubject, "SystemAdmin");
        Assert.Equal(InventoryResultCode.Conflict, (await nodes.SetVisibilityAsync(administrator, node.Id, 1, default, detail.RowVersion)).Code);
        Assert.Equal(InventoryResultCode.Success, (await nodes.RetireAsync(administrator, node.Id,
            new(edited.RowVersion), default)).Code);
        db.ChangeTracker.Clear();
        Assert.Equal(LifecycleStage.Retired, (await db.Nodes.SingleAsync(item => item.Id == node.Id)).LifecycleStage);
        Assert.Equal(2, await db.NodeOwners.CountAsync(owner => owner.NodeId == node.Id));
        var actions = await db.InventoryAuditRecords.Where(record => record.TargetId == node.Id)
            .OrderBy(record => record.CreatedAt).Select(record => record.Action).ToListAsync();
        Assert.Equal(["node.edit", "node.retire"], actions);
    }

    [Fact]
    public async Task ProfilesAreKindCheckedAuthorizedAndVersioned()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var readerSubject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Profile test" };
        var admin = new User { DisplayName = "Admin", ExternalSubjectId = subject };
        var reader = new User { DisplayName = "Reference", ExternalSubjectId = readerSubject };
        var group = new Group { Name = "Reference group", OrgUnitId = org.Id };
        var node = NewNode(org.Id);
        db.AddRange(org, admin, reader, group, node,
            new GroupMember { GroupId = group.Id, UserId = reader.Id },
            new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var auth = new NodeAuthorizationService(db);
        var profiles = new InventoryProfileService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        var principal = Principal(subject, "SystemAdmin");
        var vendor = await profiles.CreateVendorAsync(principal, new("Example vendor " + Guid.NewGuid(), "Contact", "contact@example.test", "Private notes"), default);
        Assert.Equal(InventoryResultCode.Success, vendor.Code);
        Assert.Null(await profiles.GetVendorDetailsAsync(Principal(readerSubject), vendor.Id!.Value, default));
        var vendorDetails = (await profiles.GetVendorDetailsAsync(principal, vendor.Id.Value, default))!;
        var vendorEdit = new UpdateVendorRequest(vendorDetails.RowVersion, vendorDetails.Name, "Updated contact", "updated@example.test", "Private notes");
        Assert.Equal(InventoryResultCode.Invalid, (await profiles.UpdateVendorAsync(principal, vendor.Id.Value,
            vendorEdit with { ContactEmail = "not-an-email" }, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await profiles.UpdateVendorAsync(principal, vendor.Id.Value, vendorEdit, default)).Code);
        Assert.Equal(InventoryResultCode.Conflict, (await profiles.UpdateVendorAsync(principal, vendor.Id.Value, vendorEdit, default)).Code);
        var vendorOption = Assert.Single((await profiles.ListVendorsAsync(Principal(readerSubject), default))!, item => item.Id == vendor.Id);
        Assert.Equal(2, typeof(VendorOption).GetProperties().Length);
        Assert.NotEmpty(vendorOption.Name);
        var detail = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!;
        var application = new ApplicationProfileData { VendorId = vendor.Id, TicketCategoryQueue = "Service desk", WafEnabled = true };
        var request = new UpdateProfileRequest(detail.RowVersion, new(application, null, null));
        Assert.Equal(InventoryResultCode.Forbidden, (await profiles.UpdateAsync(Principal(readerSubject), node.Id, request, default)).Code);
        Assert.Equal(InventoryResultCode.Invalid, (await profiles.UpdateAsync(principal, node.Id,
            new(detail.RowVersion, new(null, null, new ComponentProfileData())), default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await profiles.UpdateAsync(principal, node.Id, request, default)).Code);
        Assert.Equal(InventoryResultCode.Conflict, (await profiles.UpdateAsync(principal, node.Id, request, default)).Code);
        db.ChangeTracker.Clear();
        var read = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal("Service desk", read.Profile!.Application!.TicketCategoryQueue);
        Assert.True(read.Profile.Application.WafEnabled);
        var reference = (await Nodes(db).GetAsync(Principal(readerSubject), node.Id, default))!;
        Assert.NotNull(reference.Reference);
        Assert.Null(reference.Details);
    }

    [Fact]
    public async Task TaxonomyTagsRequireWriteAndPreserveInactivePresetTags()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var readerSubject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Taxonomy test" };
        var admin = new User { DisplayName = "Admin", ExternalSubjectId = subject };
        var reader = new User { DisplayName = "Reference", ExternalSubjectId = readerSubject };
        var group = new Group { Name = "Reference group", OrgUnitId = org.Id };
        var node = NewNode(org.Id);
        db.AddRange(org, admin, reader, group, node,
            new GroupMember { GroupId = group.Id, UserId = reader.Id },
            new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var auth = new NodeAuthorizationService(db);
        var taxonomy = new InventoryTaxonomyService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        var principal = Principal(subject, "SystemAdmin");
        var first = await taxonomy.CreatePresetAsync(principal, new(Guid.NewGuid().ToString(), "First fictional preset", "1"), default);
        var second = await taxonomy.CreatePresetAsync(principal, new(Guid.NewGuid().ToString(), "Second fictional preset", "1"), default);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.ActivatePresetAsync(principal, first.Id!.Value, default)).Code);
        var fieldKey = "test_" + Guid.NewGuid().ToString("N");
        db.AddRange(
            new UiLabelOverride { TaxonomyPresetId = first.Id.Value, EntityKey = "BusinessApplication", SingularLabel = "Fictional app", PluralLabel = "Fictional apps" },
            new CustomFieldDefinition { TargetNodeKind = NodeKind.UserApplication, Key = fieldKey, Label = "Test field", DataType = 2 });
        var storedNode = await db.Nodes.SingleAsync(item => item.Id == node.Id);
        storedNode.CustomAttributes = JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, string> { [fieldKey] = "test value" }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var config = (await taxonomy.ListAsync(principal, default))!;
        Assert.Contains(config.Labels, label => label.SingularLabel == "Fictional app");
        Assert.Contains(config.CustomFields, field => field.Key == fieldKey);
        var firstOption = await taxonomy.CreateOptionAsync(principal, first.Id.Value, new(2, "TEST-A", "First test tag"), default);
        var secondOption = await taxonomy.CreateOptionAsync(principal, second.Id!.Value, new(2, "TEST-B", "Second test tag"), default);
        var detail = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal("test value", detail.CustomAttributes.GetProperty(fieldKey).GetString());
        var request = new SetNodeTagsRequest(detail.RowVersion, [firstOption.Id!.Value]);
        Assert.Equal(InventoryResultCode.Forbidden, (await taxonomy.SetTagsAsync(Principal(readerSubject), node.Id, request, default)).Code);
        Assert.Equal(InventoryResultCode.Invalid, (await taxonomy.SetTagsAsync(principal, node.Id,
            new(detail.RowVersion, [secondOption.Id!.Value]), default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetTagsAsync(principal, node.Id, request, default)).Code);
        Assert.Equal(InventoryResultCode.Conflict, (await taxonomy.SetTagsAsync(principal, node.Id, request, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.ActivatePresetAsync(principal, second.Id.Value, default)).Code);
        db.ChangeTracker.Clear();
        detail = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetTagsAsync(principal, node.Id,
            new(detail.RowVersion, [secondOption.Id.Value]), default)).Code);
        db.ChangeTracker.Clear();
        var saved = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!;
        Assert.Contains(saved.Tags, tag => tag.Id == firstOption.Id);
        Assert.Contains(saved.Tags, tag => tag.Id == secondOption.Id);
        Assert.Null((await Nodes(db).GetAsync(Principal(readerSubject), node.Id, default))!.Details);
    }

    [Theory]
    [InlineData(NodeKind.TechComponent)]
    [InlineData(NodeKind.AutomatedProcess)]
    public async Task TechnicalProfilesPersistOnlyForMatchingKinds(NodeKind kind)
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Technical profile test" };
        var user = new User { DisplayName = "Admin", ExternalSubjectId = subject };
        var node = NewNode(org.Id);
        node.NodeKind = kind;
        node.ArchitectureLayer = kind == NodeKind.TechComponent ? ArchitectureLayer.Technology : ArchitectureLayer.ApplicationProcess;
        db.AddRange(org, user, node);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var principal = Principal(subject, "SystemAdmin");
        var details = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!;
        var profile = kind == NodeKind.TechComponent
            ? new NodeProfileResponse(null, null, new ComponentProfileData { HostnameOrFqdn = "test.example" })
            : new NodeProfileResponse(null, new IntegrationProfileData { DataFormat = "JSON" }, null);
        var auth = new NodeAuthorizationService(db);
        var service = new InventoryProfileService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        Assert.Equal(InventoryResultCode.Success, (await service.UpdateAsync(principal, node.Id, new(details.RowVersion, profile), default)).Code);
        db.ChangeTracker.Clear();
        var saved = (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!.Profile!;
        if (kind == NodeKind.TechComponent) Assert.Equal("test.example", saved.Component!.HostnameOrFqdn);
        else Assert.Equal("JSON", saved.Integration!.DataFormat);
    }

    [Fact]
    public async Task SimultaneousEditsDoNotOverwriteEachOther()
    {
        await using var setup = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Concurrent workflow test" };
        var user = new User { DisplayName = "Admin", ExternalSubjectId = subject };
        var node = NewNode(org.Id);
        setup.AddRange(org, user, node);
        await setup.SaveChangesAsync();
        var principal = Principal(subject, "SystemAdmin");
        var details = (await Nodes(setup).GetAsync(principal, node.Id, default))!.Details!;
        var request = new UpdateNodeRequest(details.RowVersion, "First", 1, 1, 1, null, null, null, null, null, null, []);
        await using var first = CreateContext();
        await using var second = CreateContext();
        var results = await Task.WhenAll(
            Nodes(first).UpdateAsync(principal, node.Id, request, default),
            Nodes(second).UpdateAsync(principal, node.Id, request with { Name = "Second" }, default));
        Assert.Single(results, result => result.Code == InventoryResultCode.Success);
        Assert.Single(results, result => result.Code == InventoryResultCode.Conflict);
    }

    private static Node NewNode(Guid orgId) => new()
    {
        OrgUnitId = orgId, Name = "Restricted node", ArchitectureLayer = ArchitectureLayer.ApplicationProcess,
        NodeKind = NodeKind.UserApplication, Environment = EnvironmentType.Prod, LifecycleStage = LifecycleStage.Active,
        CriticalityTier = CriticalityTier.Tier1MissionCritical, Description = "Sensitive details",
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
    };
}
