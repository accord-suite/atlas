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

    private static InventoryNodeService Nodes(InventoryDbContext db)
    {
        var authorization = new NodeAuthorizationService(db);
        var mutationLock = new InventoryMutationLock(db);
        var audit = new InventoryAuditService(db, authorization);
        var graph = new InventoryGraphService(db, authorization, mutationLock, audit);
        return new(db, authorization, mutationLock, audit,
            new InventoryProfileService(db, authorization, mutationLock, audit),
            new InventoryTaxonomyService(db, authorization, mutationLock, audit), graph);
    }

    private static InventoryGraphService Graph(InventoryDbContext db)
    {
        var authorization = new NodeAuthorizationService(db);
        return new(db, authorization, new InventoryMutationLock(db), new InventoryAuditService(db, authorization));
    }

    [Fact]
    public async Task ComponentOptionsRequireAdminAndPreserveExistingInactiveSelections()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var admin = new User { DisplayName = "Catalog administrator", ExternalSubjectId = subject };
        var org = new OrgUnit { Name = $"Catalog org unit {Guid.NewGuid():N}" };
        db.AddRange(admin, org);
        await db.SaveChangesAsync();
        var auth = new NodeAuthorizationService(db);
        var taxonomy = new InventoryTaxonomyService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        var principal = Principal(subject, "SystemAdmin");
        var optionName = $"Custom {Guid.NewGuid():N}";
        var request = new SaveComponentOptionRequest("component_type", optionName, null, 50, true);
        Assert.Equal(InventoryResultCode.Forbidden, (await taxonomy.SaveComponentOptionAsync(Principal(subject), null, request, default)).Code);
        var created = await taxonomy.SaveComponentOptionAsync(principal, null, request, default);
        Assert.Equal(InventoryResultCode.Success, created.Code);
        Assert.Equal(InventoryResultCode.Conflict, (await taxonomy.SaveComponentOptionAsync(principal, null,
            request with { Name = $"  {optionName.ToUpperInvariant()}  " }, default)).Code);
        var management = await db.ComponentOptions.SingleAsync(option => option.Group == "management" && option.Name == "Managed");
        var lifecycle = await db.ComponentOptions.SingleAsync(option => option.Group == "lifecycle" && option.Name == "Mature");
        var metadata = new ComponentMetadata(created.Id, management.Id, null, lifecycle.Id, null, "QA", "team@example.test");
        var service = Nodes(db);
        var legacyNode = await service.CreateAsync(principal,
            new($"Legacy lifecycle {Guid.NewGuid():N}", 2, org.Id, 1, 1, 2, null), default);
        Assert.Equal(InventoryResultCode.Success, legacyNode.Code);
        var legacyDetail = (await service.GetAsync(principal, legacyNode.Id!.Value, default))!.Details!;
        Assert.Equal(lifecycle.Id, legacyDetail.ComponentMetadata!.LifecycleOptionId);
        var createNode = new CreateNodeRequest($"Catalog node {Guid.NewGuid():N}", 2, org.Id, 1, 1, 2, null,
            ComponentMetadata: metadata);
        var node = await service.CreateAsync(principal, createNode, default);
        Assert.Equal(InventoryResultCode.Success, node.Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SaveComponentOptionAsync(principal, created.Id,
            request with { IsActive = false }, default)).Code);
        var denied = await service.CreateAsync(principal, createNode with { Name = $"Invalid {Guid.NewGuid():N}" }, default);
        Assert.Equal(InventoryResultCode.Invalid, denied.Code);
        var detail = (await service.GetAsync(principal, node.Id!.Value, default))!.Details!;
        Assert.Equal(metadata, detail.ComponentMetadata);
        Assert.Equal("Tier2High", detail.CriticalityTier);
        var update = new UpdateNodeRequest(detail.RowVersion, detail.Name, 1, 1, 2, null, null, null, null, null, null, [], metadata);
        Assert.Equal(InventoryResultCode.Success, (await service.UpdateAsync(principal, node.Id.Value, update, default)).Code);
        Assert.Equal(InventoryResultCode.Invalid, (await taxonomy.SaveComponentOptionAsync(principal, created.Id,
            request with { Group = "fit", IsActive = true }, default)).Code);
    }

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
    public async Task DependencyListsRequireReadAccessAndExcludeHiddenEndpoints()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Dependency visibility test" };
        var user = new User { DisplayName = "Partner", ExternalSubjectId = subject };
        var group = new Group { Name = "Reference", OrgUnitId = org.Id };
        var readable = NewNode(org.Id);
        readable.VisibilityTier = VisibilityTier.Internal;
        var reference = NewNode(org.Id);
        var hidden = NewNode(org.Id);
        db.AddRange(org, user, group, readable, reference, hidden,
            new GroupMember { GroupId = group.Id, UserId = user.Id },
            new NodeGroupPermission { NodeId = reference.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference },
            new DependencyEdge
            {
                SourceNodeId = reference.Id, TargetNodeId = readable.Id, CreatedByUserId = user.Id,
                RequestDirection = DependencyRequestDirection.TargetToSource,
                Notes = "Private relationship notes", NetworkProtocol = "HTTPS", NetworkPort = 443,
                EncryptionRequirement = "Transport encryption"
            },
            new DependencyEdge { SourceNodeId = hidden.Id, TargetNodeId = readable.Id, CreatedByUserId = user.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var graph = Graph(db);
        var principal = Principal(subject);
        Assert.Null(await graph.ListForNodeAsync(principal, reference.Id, default));
        var visible = await graph.ListForNodeAsync(principal, readable.Id, default);
        Assert.NotNull(visible);
        var sanitized = Assert.Single(visible);
        Assert.Equal(reference.Id, sanitized.ProviderNodeId);
        Assert.Null(sanitized.RelationshipType);
        Assert.Null(sanitized.RequestDirection);
        Assert.Null(sanitized.Notes);
        Assert.Null(sanitized.NetworkProtocol);
        Assert.Null(sanitized.NetworkPort);
        Assert.Null(sanitized.EncryptionRequirement);
        var permission = await db.NodeGroupPermissions.SingleAsync(item => item.NodeId == reference.Id);
        permission.AccessLevel = NodeAccessLevel.Read;
        await db.SaveChangesAsync();
        var readableEdges = await graph.ListForNodeAsync(principal, readable.Id, default);
        var full = Assert.Single(readableEdges!);
        Assert.Equal((short)DependencyRelationshipType.DependsOn, full.RelationshipType);
        Assert.Equal((short)DependencyRequestDirection.TargetToSource, full.RequestDirection);
        Assert.Equal("Private relationship notes", full.Notes);
        Assert.Equal("HTTPS", full.NetworkProtocol);
        Assert.Equal(443, full.NetworkPort);
        Assert.Equal("Transport encryption", full.EncryptionRequirement);
    }

    [Fact]
    public async Task DependencyMapExcludesHiddenTopologyAndRedactsReferenceRelationships()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Map visibility test" };
        var user = new User { DisplayName = "Map partner", ExternalSubjectId = subject };
        var group = new Group { Name = "Map reference", OrgUnitId = org.Id };
        var readable = NewNode(org.Id);
        readable.VisibilityTier = VisibilityTier.Internal;
        var firstReference = NewNode(org.Id);
        var secondReference = NewNode(org.Id);
        var hidden = NewNode(org.Id);
        var permittedEdge = new DependencyEdge
        {
            SourceNodeId = firstReference.Id, TargetNodeId = readable.Id, CreatedByUserId = user.Id,
            ApprovalStatus = DependencyApprovalStatus.Approved,
            RequestDirection = DependencyRequestDirection.TargetToSource, NetworkProtocol = "HTTPS", NetworkPort = 443,
            EncryptionRequirement = "Transport encryption"
        };
        db.AddRange(org, user, group, readable, firstReference, secondReference, hidden, permittedEdge,
            new GroupMember { GroupId = group.Id, UserId = user.Id },
            new NodeGroupPermission { NodeId = firstReference.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference },
            new NodeGroupPermission { NodeId = secondReference.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference },
            new DependencyEdge { SourceNodeId = firstReference.Id, TargetNodeId = secondReference.Id, CreatedByUserId = user.Id, ApprovalStatus = DependencyApprovalStatus.Approved },
            new DependencyEdge { SourceNodeId = hidden.Id, TargetNodeId = readable.Id, CreatedByUserId = user.Id, ApprovalStatus = DependencyApprovalStatus.Approved });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var graph = Graph(db);
        var principal = Principal(subject);
        var map = await graph.GetMapAsync(principal, default);
        Assert.NotNull(map);
        Assert.Contains(map.Nodes, node => node.Id == firstReference.Id);
        Assert.Contains(map.Nodes, node => node.Id == secondReference.Id);
        Assert.DoesNotContain(map.Nodes, node => node.Id == hidden.Id);
        var edge = Assert.Single(map.Edges, item => item.Id == permittedEdge.Id);
        Assert.Null(edge.RequestDirection);
        Assert.Null(edge.NetworkProtocol);
        Assert.Null(edge.NetworkPort);
        Assert.Null(edge.EncryptionRequirement);
        Assert.DoesNotContain(map.Edges, item => item.ProviderNodeId == hidden.Id || item.ConsumerNodeId == hidden.Id);
        Assert.DoesNotContain(map.Edges, item => item.ProviderNodeId == firstReference.Id && item.ConsumerNodeId == secondReference.Id);
        using var json = JsonSerializer.SerializeToDocument(
            Assert.Single(map.Nodes, node => node.Id == firstReference.Id), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(["effectiveStatus", "id", "name", "nodeKind"],
            json.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());

        var permission = await db.NodeGroupPermissions.SingleAsync(item => item.NodeId == firstReference.Id);
        permission.AccessLevel = NodeAccessLevel.Read;
        await db.SaveChangesAsync();
        var upgraded = await graph.GetMapAsync(principal, default);
        Assert.NotNull(upgraded);
        var readableEdge = Assert.Single(upgraded.Edges, item => item.Id == permittedEdge.Id);
        Assert.Equal((short)DependencyRequestDirection.TargetToSource, readableEdge.RequestDirection);
        Assert.Equal("HTTPS", readableEdge.NetworkProtocol);
        Assert.Equal(443, readableEdge.NetworkPort);
        Assert.Equal("Transport encryption", readableEdge.EncryptionRequirement);

        var member = await db.GroupMembers.SingleAsync(item => item.GroupId == group.Id && item.UserId == user.Id);
        db.GroupMembers.Remove(member);
        await db.SaveChangesAsync();
        var revoked = await graph.GetMapAsync(principal, default);
        Assert.NotNull(revoked);
        Assert.DoesNotContain(revoked.Nodes, node => node.Id == firstReference.Id || node.Id == secondReference.Id);
        Assert.DoesNotContain(revoked.Edges, item => item.Id == permittedEdge.Id);
        Assert.Null(await graph.GetMapAsync(Principal(Guid.NewGuid().ToString()), default));
    }

    [Fact]
    public async Task DependencyMapIncludesNodesBeyondFormerLimit()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Map limit test" };
        var user = new User { DisplayName = "Map viewer", ExternalSubjectId = subject };
        var group = new Group { Name = "Map scope", OrgUnitId = org.Id };
        db.AddRange(org, user, group, new GroupMember { GroupId = group.Id, UserId = user.Id });
        await db.SaveChangesAsync();
        var graph = Graph(db);
        var principal = Principal(subject);
        var baseline = await graph.GetMapAsync(principal, default);
        Assert.NotNull(baseline);
        Assert.False(baseline.IsPartial);
        var newNodeCount = 500 - baseline.Nodes.Count;
        foreach (var index in Enumerable.Range(0, newNodeCount))
        {
            var node = NewNode(org.Id);
            node.Name = $"Map limit {index:D4}";
            db.AddRange(node, new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var exact = await graph.GetMapAsync(principal, default);
        Assert.NotNull(exact);
        Assert.False(exact.IsPartial);
        Assert.Equal(500, exact.Nodes.Count);
        var extra = NewNode(org.Id);
        db.AddRange(extra, new NodeGroupPermission { NodeId = extra.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference });
        await db.SaveChangesAsync();
        var map = await graph.GetMapAsync(principal, default);
        Assert.NotNull(map);
        Assert.False(map.IsPartial);
        Assert.Equal(501, map.Nodes.Count);
        Assert.Contains(map.Nodes, node => node.Id == extra.Id);
    }

    [Fact]
    public async Task DependencyMapIncludesEdgesBeyondFormerLimit()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Map edge limit test" };
        var user = new User { DisplayName = "Map edge viewer", ExternalSubjectId = subject };
        var group = new Group { Name = "Map edge scope", OrgUnitId = org.Id };
        db.AddRange(org, user, group, new GroupMember { GroupId = group.Id, UserId = user.Id });
        var nodes = Enumerable.Range(0, 65).Select(index =>
        {
            var node = NewNode(org.Id);
            node.Name = $"Edge limit {index:D2}";
            return node;
        }).ToArray();
        db.AddRange(nodes);
        db.AddRange(nodes.Select(node => new NodeGroupPermission
            { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Read }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var graph = Graph(db);
        var principal = Principal(subject);
        var baseline = await graph.GetMapAsync(principal, default);
        Assert.NotNull(baseline);
        Assert.False(baseline.IsPartial);
        var edgeCount = 2000 - baseline.Edges.Count;
        var pairs = (from source in Enumerable.Range(0, nodes.Length)
                     from target in Enumerable.Range(source + 1, nodes.Length - source - 1)
                     select (Source: nodes[source].Id, Target: nodes[target].Id)).Take(edgeCount + 1).ToArray();
        Assert.Equal(edgeCount + 1, pairs.Length);
        db.AddRange(pairs.Take(edgeCount).Select(pair => new DependencyEdge
            { SourceNodeId = pair.Source, TargetNodeId = pair.Target, CreatedByUserId = user.Id, ApprovalStatus = DependencyApprovalStatus.Approved }));
        await db.SaveChangesAsync();
        var exact = await graph.GetMapAsync(principal, default);
        Assert.NotNull(exact);
        Assert.False(exact.IsPartial);
        Assert.Equal(2000, exact.Edges.Count);
        db.Add(new DependencyEdge
            { SourceNodeId = pairs[^1].Source, TargetNodeId = pairs[^1].Target, CreatedByUserId = user.Id, ApprovalStatus = DependencyApprovalStatus.Approved });
        await db.SaveChangesAsync();
        var complete = await graph.GetMapAsync(principal, default);
        Assert.NotNull(complete);
        Assert.False(complete.IsPartial);
        Assert.Equal(2001, complete.Edges.Count);
    }

    [Fact]
    public async Task DependencyMapPagesCoverAuthorizedNodesAndCrossPageRelationshipsWithoutHiddenData()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Paged map test" };
        var user = new User { DisplayName = "Paged viewer", ExternalSubjectId = subject };
        var group = new Group { Name = "Paged access", OrgUnitId = org.Id };
        var readable = NewNode(org.Id);
        readable.VisibilityTier = VisibilityTier.Internal;
        var hidden = NewNode(org.Id);
        var references = Enumerable.Range(0, InventoryGraphService.MapPageNodeLimit + 1)
            .Select(_ => NewNode(org.Id)).ToArray();
        var visibleEdges = references.Take(InventoryGraphService.MapPageEdgeLimit + 1)
            .Select(node => new DependencyEdge
            {
                SourceNodeId = readable.Id, TargetNodeId = node.Id, CreatedByUserId = user.Id,
                ApprovalStatus = DependencyApprovalStatus.Approved,
                RequestDirection = DependencyRequestDirection.SourceToTarget,
                Notes = "Private notes", NetworkProtocol = "HTTPS", NetworkPort = 443, EncryptionRequirement = "Transport encryption"
            }).ToArray();
        db.AddRange(org, user, group, readable, hidden);
        db.AddRange(references);
        db.AddRange(visibleEdges);
        db.Add(new GroupMember { GroupId = group.Id, UserId = user.Id });
        db.AddRange(references.Select(node =>
            new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference }));
        db.AddRange(
            new DependencyEdge { SourceNodeId = readable.Id, TargetNodeId = hidden.Id, CreatedByUserId = user.Id, ApprovalStatus = DependencyApprovalStatus.Approved },
            new DependencyEdge { SourceNodeId = references[0].Id, TargetNodeId = references[1].Id, CreatedByUserId = user.Id, ApprovalStatus = DependencyApprovalStatus.Approved });
        var proposed = new DependencyEdge { SourceNodeId = references[^1].Id, TargetNodeId = readable.Id, CreatedByUserId = user.Id };
        var flagged = new DependencyEdge
        {
            SourceNodeId = references[^2].Id, TargetNodeId = readable.Id, CreatedByUserId = user.Id,
            ApprovalStatus = DependencyApprovalStatus.FlaggedForReview
        };
        db.AddRange(proposed, flagged);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var graph = Graph(db);
        var principal = Principal(subject);

        var firstNodes = (await graph.GetMapPageAsync(principal, false, null, default))!;
        Assert.Equal(InventoryGraphService.MapPageNodeLimit, firstNodes.Nodes.Count);
        Assert.NotNull(firstNodes.NextCursor);
        var nodeIds = firstNodes.Nodes.Select(node => node.Id).ToList();
        var nodeCursor = firstNodes.NextCursor;
        while (nodeCursor is Guid nextNode)
        {
            var page = (await graph.GetMapPageAsync(principal, false, nextNode, default))!;
            Assert.True(page.Nodes.Count <= InventoryGraphService.MapPageNodeLimit);
            Assert.DoesNotContain(page.Nodes, node => nodeIds.Contains(node.Id));
            nodeIds.AddRange(page.Nodes.Select(node => node.Id));
            if (page.NextCursor is not null) Assert.NotEqual(nodeCursor, page.NextCursor);
            nodeCursor = page.NextCursor;
        }
        Assert.Contains(readable.Id, nodeIds);
        Assert.All(references, node => Assert.Contains(node.Id, nodeIds));
        Assert.DoesNotContain(hidden.Id, nodeIds);
        var exactNodes = (await graph.GetMapPageAsync(principal, false,
            nodeIds[nodeIds.Count - InventoryGraphService.MapPageNodeLimit - 1], default))!;
        Assert.Equal(InventoryGraphService.MapPageNodeLimit, exactNodes.Nodes.Count);
        Assert.Null(exactNodes.NextCursor);

        var readablePage = nodeIds.IndexOf(readable.Id) / InventoryGraphService.MapPageNodeLimit;
        var opposite = references.First(node =>
            nodeIds.IndexOf(node.Id) / InventoryGraphService.MapPageNodeLimit != readablePage).Id;
        if (visibleEdges.All(edge => edge.TargetNodeId != opposite))
        {
            var changedId = visibleEdges[^1].Id;
            var changed = await db.DependencyEdges.SingleAsync(edge => edge.Id == changedId);
            changed.TargetNodeId = opposite;
            await db.SaveChangesAsync();
        }
        var firstEdges = (await graph.GetMapPageAsync(principal, true, null, default))!;
        Assert.Equal(InventoryGraphService.MapPageEdgeLimit, firstEdges.Edges.Count);
        Assert.NotNull(firstEdges.NextCursor);
        async Task<List<DependencyResponse>> ReadEdgesAsync()
        {
            var result = new List<DependencyResponse>();
            Guid? cursor = null;
            do
            {
                var page = (await graph.GetMapPageAsync(principal, true, cursor, default))!;
                Assert.True(page.Edges.Count <= InventoryGraphService.MapPageEdgeLimit);
                Assert.True(page.Nodes.Count <= InventoryGraphService.MapPageNodeLimit);
                Assert.DoesNotContain(page.Nodes, node => node.Id == hidden.Id);
                Assert.DoesNotContain(page.Edges, edge => result.Any(previous => previous.Id == edge.Id));
                result.AddRange(page.Edges);
                if (page.NextCursor is not null) Assert.NotEqual(cursor, page.NextCursor);
                cursor = page.NextCursor;
            } while (cursor is not null);
            return result;
        }
        var allEdges = await ReadEdgesAsync();
        Assert.DoesNotContain(allEdges, edge => edge.Id == proposed.Id || edge.Id == flagged.Id);
        Assert.DoesNotContain((await graph.GetMapAsync(principal, default))!.Edges,
            edge => edge.Id == proposed.Id || edge.Id == flagged.Id);
        var pendingForReview = (await graph.ListForNodeAsync(principal, readable.Id, default))!;
        Assert.Contains(pendingForReview, edge => edge.Id == proposed.Id);
        Assert.Contains(pendingForReview, edge => edge.Id == flagged.Id);
        var ownIds = visibleEdges.Select(edge => edge.Id).ToHashSet();
        var ownEdges = allEdges.Where(edge => ownIds.Contains(edge.Id)).ToArray();
        Assert.Equal(visibleEdges.Length, ownEdges.Length);
        Assert.Contains(ownEdges, edge => nodeIds.IndexOf(edge.ProviderNodeId) / InventoryGraphService.MapPageNodeLimit !=
            nodeIds.IndexOf(edge.ConsumerNodeId) / InventoryGraphService.MapPageNodeLimit);
        var exactEdges = (await graph.GetMapPageAsync(principal, true,
            allEdges[allEdges.Count - InventoryGraphService.MapPageEdgeLimit - 1].Id, default))!;
        Assert.Equal(InventoryGraphService.MapPageEdgeLimit, exactEdges.Edges.Count);
        Assert.Null(exactEdges.NextCursor);
        Assert.All(ownEdges, edge =>
        {
            Assert.Null(edge.RequestDirection);
            Assert.Null(edge.Notes);
            Assert.Null(edge.NetworkProtocol);
            Assert.Null(edge.NetworkPort);
            Assert.Null(edge.EncryptionRequirement);
        });
        var serialized = JsonSerializer.SerializeToElement(firstEdges.Nodes[0], new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(["effectiveStatus", "id", "name", "nodeKind"],
            serialized.EnumerateObject().Select(property => property.Name).Order().ToArray());
        var permission = await db.NodeGroupPermissions.SingleAsync(item => item.NodeId == references[0].Id);
        permission.AccessLevel = NodeAccessLevel.Read;
        await db.SaveChangesAsync();
        var upgraded = Assert.Single(await ReadEdgesAsync(),
            edge => ownIds.Contains(edge.Id) && edge.ConsumerNodeId == references[0].Id);
        Assert.Equal((short)DependencyRequestDirection.SourceToTarget, upgraded.RequestDirection);
        Assert.Equal("HTTPS", upgraded.NetworkProtocol);
        Assert.Equal("Transport encryption", upgraded.EncryptionRequirement);
        db.GroupMembers.Remove(await db.GroupMembers.SingleAsync(member => member.UserId == user.Id));
        await db.SaveChangesAsync();
        Assert.DoesNotContain(await ReadEdgesAsync(), edge => ownIds.Contains(edge.Id));
        Assert.Null(await graph.GetMapPageAsync(Principal(Guid.NewGuid().ToString()), true, null, default));
    }

    [Fact]
    public async Task DirectoryProjectsProfilesOnlyForReadableNodes()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Directory visibility test" };
        var user = new User { DisplayName = "Partner", ExternalSubjectId = subject };
        var group = new Group { Name = "Reference", OrgUnitId = org.Id };
        var vendor = new Vendor { Name = "Visible vendor" };
        var application = NewNode(org.Id);
        application.VisibilityTier = VisibilityTier.Internal;
        var integration = NewNode(org.Id);
        integration.NodeKind = NodeKind.AutomatedProcess;
        integration.VisibilityTier = VisibilityTier.Internal;
        var reference = NewNode(org.Id);
        db.AddRange(org, user, group, vendor, application, integration, reference,
            new GroupMember { GroupId = group.Id, UserId = user.Id },
            new NodeGroupPermission { NodeId = reference.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference },
            new ApplicationProfile { NodeId = application.Id, VendorId = vendor.Id, TargetState = "Invest", WafEnabled = true },
            new ApplicationProfile { NodeId = reference.Id, TargetState = "Private", WafEnabled = false },
            new IntegrationProfile { NodeId = integration.Id, InterfaceType = "REST", Frequency = "Daily", SlaWindow = "Business hours" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var directory = await Nodes(db).ListDirectoryAsync(Principal(subject), default);
        Assert.NotNull(directory);
        var readableApplication = Assert.Single(directory, item => item.Id == application.Id);
        Assert.True(readableApplication.CanRead);
        Assert.Equal("Visible vendor", readableApplication.Application?.Vendor);
        Assert.True(readableApplication.Application?.WafEnabled);
        var readableIntegration = Assert.Single(directory, item => item.Id == integration.Id);
        Assert.Equal("REST", readableIntegration.Integration?.InterfaceType);
        Assert.Equal("Business hours", readableIntegration.Integration?.SlaWindow);
        var referenceItem = Assert.Single(directory, item => item.Id == reference.Id);
        using var json = JsonSerializer.SerializeToDocument(referenceItem, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(["effectiveStatus", "id", "name", "nodeKind"],
            json.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());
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
    public async Task OwnedServiceListIncludesOnlyOwnedNodesAlreadyVisibleToCaller()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Owned services test" };
        var user = new User { DisplayName = "Owner", Email = "owner@example.test", ExternalSubjectId = subject };
        var group = new Group { Name = "Reference group", OrgUnitId = org.Id };
        var internalOwned = NewNode(org.Id);
        internalOwned.Name = "Visible owned service";
        internalOwned.VisibilityTier = VisibilityTier.Internal;
        var restrictedOwned = NewNode(org.Id);
        restrictedOwned.Name = "Reference-only owned service";
        restrictedOwned.KnowledgebaseUrl = "https://kb.example.test/restricted";
        var hiddenOwned = NewNode(org.Id);
        hiddenOwned.Name = "Hidden owned service";
        var visibleNotOwned = NewNode(org.Id);
        visibleNotOwned.Name = "Visible unowned service";
        visibleNotOwned.VisibilityTier = VisibilityTier.Internal;
        db.AddRange(org, user, group, internalOwned, restrictedOwned, hiddenOwned, visibleNotOwned,
            new GroupMember { GroupId = group.Id, UserId = user.Id },
            new NodeGroupPermission
            {
                NodeId = restrictedOwned.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference
            },
            new NodeOwner { NodeId = internalOwned.Id, UserId = user.Id, OwnerType = NodeOwnerType.Technical },
            new NodeOwner { NodeId = restrictedOwned.Id, UserId = user.Id, OwnerType = NodeOwnerType.Business },
            new NodeOwner { NodeId = hiddenOwned.Id, UserId = user.Id, OwnerType = NodeOwnerType.Technical },
            new ApplicationProfile
            {
                NodeId = internalOwned.Id,
                TicketCategoryQueue = "Fictional support queue",
                Aliases = "Fictional alias"
            },
            new ApplicationProfile
            {
                NodeId = restrictedOwned.Id,
                TicketCategoryQueue = "Private reference queue",
                Aliases = "Private reference alias"
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var owned = await Nodes(db).ListOwnedAsync(Principal(subject), default);

        Assert.NotNull(owned);
        Assert.Equal(["Reference-only owned service", "Visible owned service"], owned.Select(node => node.Name).Order().ToArray());
        Assert.DoesNotContain(owned, node => node.Id == hiddenOwned.Id);
        Assert.DoesNotContain(owned, node => node.Id == visibleNotOwned.Id);

        var operational = await Nodes(db).ListOperationalAsync(Principal(subject), default)
            ?? throw new InvalidOperationException("Operational inventory should be available to the mapped user.");
        var readable = Assert.Single(operational, node => node.Id == internalOwned.Id);
        Assert.Equal("Fictional support queue", readable.TicketCategoryQueue);
        Assert.Equal("Fictional alias", readable.Aliases);
        Assert.Equal("owner@example.test", Assert.Single(readable.Owners!).Email);
        Assert.Empty(Assert.Single(operational, node => node.Id == visibleNotOwned.Id).Owners!);
        var reference = Assert.Single(operational, node => node.Id == restrictedOwned.Id);
        Assert.Null(reference.DirectStatus);
        Assert.Null(reference.KnowledgebaseUrl);
        Assert.Null(reference.TicketCategoryQueue);
        Assert.Null(reference.Aliases);
        Assert.Null(reference.Owners);
        Assert.DoesNotContain(operational, node => node.Id == hiddenOwned.Id);
        var inventory = await Nodes(db).ListInventoryAsync(Principal(subject), default)
            ?? throw new InvalidOperationException("Inventory should be available to the mapped user.");
        var readableInventory = Assert.Single(inventory, node => node.Id == internalOwned.Id);
        Assert.Equal(org.Name, readableInventory.OrgUnitName);
        using var readableJson = JsonSerializer.SerializeToDocument(readableInventory, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(org.Name, readableJson.RootElement.GetProperty("orgUnitName").GetString());
        Assert.False(readableJson.RootElement.TryGetProperty("organization", out _));
        Assert.Equal(internalOwned.Environment.ToString(), readableInventory.Environment);
        Assert.Equal(internalOwned.LifecycleStage.ToString(), readableInventory.LifecycleStage);
        Assert.Equal(["Owner"], readableInventory.Owners);
        Assert.DoesNotContain(inventory, node => node.Id == hiddenOwned.Id);
        using var referenceJson = JsonSerializer.SerializeToDocument(
            Assert.Single(inventory, node => node.Id == restrictedOwned.Id), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(["effectiveStatus", "id", "name", "nodeKind"],
            referenceJson.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());
        var serviceDesk = await Nodes(db).ListOperationalAsync(Principal(subject, "ServiceDesk"), default)
            ?? throw new InvalidOperationException("Service desk inventory should be available to the mapped user.");
        Assert.Contains(serviceDesk, node => node.Id == hiddenOwned.Id);
    }

    [Fact]
    public async Task OutageMuteStateIsOwnerScopedAndReportsExpiredMutesAsInactive()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var outsiderSubject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Mute state test" };
        var user = new User { DisplayName = "Service owner", ExternalSubjectId = subject };
        var outsider = new User { DisplayName = "Unrelated user", ExternalSubjectId = outsiderSubject };
        var node = NewNode(org.Id);
        var started = DateTimeOffset.UtcNow;
        var outage = new Outage
        {
            Title = "Fictional service interruption",
            Type = OutageType.Planned,
            Severity = IncidentSeverity.Minor,
            Frequency = IncidentFrequency.Rare,
            StartsAt = started,
            ActivatedAt = started,
            CreatedByUserId = user.Id,
            CreatedAt = started
        };
        db.AddRange(org, user, outsider, node, outage,
            new NodeOwner { NodeId = node.Id, UserId = user.Id, OwnerType = NodeOwnerType.Technical },
            new OutageComponent { OutageId = outage.Id, NodeId = node.Id },
            new OutageMute { OutageId = outage.Id, UserId = user.Id, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var preferences = new InventoryNotificationPreferenceService(db, new NodeAuthorizationService(db));

        var active = await preferences.GetOutageMuteAsync(Principal(subject), outage.Id, default);
        Assert.Equal(InventoryResultCode.Success, active.Code);
        Assert.True(active.State?.IsMuted);
        Assert.Null(active.State?.MutedUntil);
        Assert.Equal(InventoryResultCode.Forbidden,
            (await preferences.GetOutageMuteAsync(Principal(outsiderSubject), outage.Id, default)).Code);

        var savedMute = await db.OutageMutes.SingleAsync(item => item.OutageId == outage.Id && item.UserId == user.Id);
        savedMute.MutedUntil = DateTimeOffset.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var expired = await preferences.GetOutageMuteAsync(Principal(subject), outage.Id, default);
        Assert.Equal(InventoryResultCode.Success, expired.Code);
        Assert.False(expired.State?.IsMuted);
    }

    [Fact]
    public async Task CreationIsScopedAndAssignsOwner()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Creation test" };
        var otherOrg = new OrgUnit { Name = "Other org unit" };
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
    public async Task TechnologySublayerIsValidatedPreservedForOlderClientsAndOnlyShownWithReadAccess()
    {
        await using var db = CreateContext();
        var adminSubject = Guid.NewGuid().ToString();
        var readerSubject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Technology sublayer test" };
        var admin = new User { DisplayName = "Admin", ExternalSubjectId = adminSubject };
        var reader = new User { DisplayName = "Partner", ExternalSubjectId = readerSubject };
        var group = new Group { Name = "Technology access", OrgUnitId = org.Id };
        var node = NewNode(org.Id);
        node.NodeKind = NodeKind.TechComponent;
        node.ArchitectureLayer = ArchitectureLayer.Technology;
        db.AddRange(org, admin, reader, group, node,
            new GroupMember { GroupId = group.Id, UserId = reader.Id },
            new NodeGroupPermission { NodeId = node.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var auth = new NodeAuthorizationService(db);
        var profiles = new InventoryProfileService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        var principal = Principal(adminSubject, "SystemAdmin");
        var nodes = Nodes(db);
        var detail = (await nodes.GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal(InventoryResultCode.Invalid, (await profiles.UpdateAsync(principal, node.Id,
            new(detail.RowVersion, new(null, null, new ComponentProfileData { TechnologySublayer = 42 })), default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await profiles.UpdateAsync(principal, node.Id,
            new(detail.RowVersion, new(null, null, new ComponentProfileData { TechnologySublayer = 1 })), default)).Code);
        db.ChangeTracker.Clear();

        detail = (await nodes.GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal((short)1, detail.Profile!.Component!.TechnologySublayer);
        var reference = Assert.Single((await nodes.ListOperationalAsync(Principal(readerSubject), default))!, item => item.Id == node.Id);
        Assert.Null(reference.TechnologySublayer);
        Assert.Null(reference.CriticalityTier);
        var permission = await db.NodeGroupPermissions.SingleAsync(item => item.NodeId == node.Id);
        permission.AccessLevel = NodeAccessLevel.Read;
        await db.SaveChangesAsync();
        var readable = Assert.Single((await nodes.ListOperationalAsync(Principal(readerSubject), default))!, item => item.Id == node.Id);
        Assert.Equal((short)1, readable.TechnologySublayer);
        Assert.Equal((short)node.CriticalityTier, readable.CriticalityTier);

        var legacyProfile = JsonSerializer.Deserialize<ComponentProfileData>(
            """{"hostnameOrFqdn":"legacy.example"}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(InventoryResultCode.Success, (await profiles.UpdateAsync(principal, node.Id,
            new(detail.RowVersion, new(null, null, legacyProfile)), default)).Code);
        db.ChangeTracker.Clear();
        detail = (await nodes.GetAsync(principal, node.Id, default))!.Details!;
        Assert.Equal((short)1, detail.Profile!.Component!.TechnologySublayer);
        Assert.Equal("legacy.example", detail.Profile.Component.HostnameOrFqdn);
        Assert.Equal(InventoryResultCode.Success, (await profiles.UpdateAsync(principal, node.Id,
            new(detail.RowVersion, new(null, null, new ComponentProfileData { TechnologySublayer = null })), default)).Code);
        db.ChangeTracker.Clear();
        Assert.Null((await nodes.GetAsync(principal, node.Id, default))!.Details!.Profile!.Component!.TechnologySublayer);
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

    [Fact]
    public async Task LegacyManualStatusCanBeClearedAfterMultipleChanges()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Status time {Guid.NewGuid():N}" };
        var admin = new User { DisplayName = "Status administrator", ExternalSubjectId = subject };
        var node = NewNode(org.Id);
        db.AddRange(org, admin, node);
        await db.SaveChangesAsync();
        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetStatusSourceAsync(principal, node.Id,
            "Manual", Guid.Empty, (short)HealthStatus.Outage, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetStatusSourceAsync(principal, node.Id,
            "Manual", Guid.Empty, (short)HealthStatus.Degraded, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetStatusSourceAsync(principal, node.Id,
            "Manual", Guid.Empty, null, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetStatusSourceAsync(principal, node.Id,
            "Manual", Guid.Empty, (short)HealthStatus.Outage, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetStatusSourceAsync(principal, node.Id,
            "Manual", Guid.Empty, null, default)).Code);
        var manual = (await graph.GetStatusHistoryAsync(principal, node.Id, default))!
            .Where(item => item.SourceType == "Manual").OrderBy(item => item.EffectiveFrom).ToArray();
        Assert.Equal(3, manual.Length);
        Assert.NotNull(manual[0].EffectiveTo);
        Assert.NotNull(manual[1].EffectiveTo);
        Assert.NotNull(manual[2].EffectiveTo);
        Assert.Equal("Healthy", (await Nodes(db).GetAsync(principal, node.Id, default))!.Details!.EffectiveStatus);
        Assert.Equal(3, (await graph.GetComponentStatusAsync(principal, node.Id, default))!.ManualIntervals.Count);
        Assert.Equal(InventoryResultCode.NotFound, (await graph.SetStatusSourceAsync(Principal(subject), node.Id,
            "Manual", Guid.Empty, null, default)).Code);
    }

    [Fact]
    public async Task DependencyApprovalAndOverlappingStatusSourcesPropagateAndRetainHistory()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Graph status test" };
        var admin = new User { DisplayName = "Graph administrator", ExternalSubjectId = subject };
        var provider = NewNode(org.Id);
        var consumer = NewNode(org.Id);
        consumer.Name = $"Consumer {Guid.NewGuid():N}";
        db.AddRange(org, admin, provider, consumer);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var nodes = Nodes(db);
        var created = await graph.CreateAsync(principal, consumer.Id,
            new(provider.Id, (short)DependencySeverity.Soft), default);
        Assert.Equal(InventoryResultCode.Success, created.Code);
        var pendingEdges = await graph.ListForNodeAsync(principal, consumer.Id, default);
        Assert.NotNull(pendingEdges);
        Assert.Equal((short)DependencyApprovalStatus.ProposedByDept, Assert.Single(pendingEdges).ApprovalStatus);

        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, provider.Id, "Manual", Guid.Empty,
                (short)HealthStatus.Outage, default)).Code);
        Assert.Equal("Healthy", (await nodes.GetAsync(principal, consumer.Id, default))!.Details!.EffectiveStatus);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetApprovalAsync(principal, consumer.Id, created.Id!.Value,
                (short)DependencyApprovalStatus.Approved, default)).Code);
        Assert.Equal("Degraded", (await nodes.GetAsync(principal, consumer.Id, default))!.Details!.EffectiveStatus);

        var secondSource = Guid.NewGuid();
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, provider.Id, "Outage", secondSource,
                (short)HealthStatus.Outage, default)).Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, provider.Id, "Manual", Guid.Empty, null, default)).Code);
        Assert.Equal("Outage", (await nodes.GetAsync(principal, provider.Id, default))!.Details!.DirectStatus);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, provider.Id, "Outage", secondSource, null, default)).Code);
        Assert.Equal("Healthy", (await nodes.GetAsync(principal, provider.Id, default))!.Details!.EffectiveStatus);
        Assert.Equal("Healthy", (await nodes.GetAsync(principal, consumer.Id, default))!.Details!.EffectiveStatus);
        var history = await graph.GetStatusHistoryAsync(principal, consumer.Id, default);
        Assert.NotNull(history);
        Assert.Contains(history, item => item.Status == "Degraded" && item.IsEffective && item.EffectiveTo is not null);
    }

    [Fact]
    public async Task ApprovedHostingPropagatesFullOutage()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Hard and hosted graph test" };
        var admin = new User { DisplayName = "Graph administrator", ExternalSubjectId = subject };
        var provider = NewNode(org.Id);
        var consumer = NewNode(org.Id);
        var host = NewNode(org.Id);
        var hosted = NewNode(org.Id);
        var hostType = await db.ComponentOptions.SingleAsync(option => option.Group == "component_type" && option.Name == "Server");
        var hostedType = await db.ComponentOptions.SingleAsync(option => option.Group == "component_type" && option.Name == "Database");
        host.ComponentTypeId = hostType.Id;
        hosted.ComponentTypeId = hostedType.Id;
        consumer.Name = "Hard dependency consumer";
        host.Name = "Hosting provider";
        hosted.Name = "Hosted service";
        db.AddRange(org, admin, provider, consumer, host, hosted);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var hard = await graph.CreateAsync(principal, consumer.Id,
            new(provider.Id, (short)DependencySeverity.Hard), default);
        var hostedOn = await graph.CreateAsync(principal, hosted.Id,
            new(host.Id, (short)DependencySeverity.Soft, (short)DependencyRelationshipType.HostedOn), default);
        Assert.Equal(InventoryResultCode.Success, hard.Code);
        Assert.Equal(InventoryResultCode.Success, hostedOn.Code);
        var auth = new NodeAuthorizationService(db);
        var taxonomy = new InventoryTaxonomyService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        var rule = new HostingTypeRuleResponse(hostType.Id, hostedType.Id);
        Assert.Equal(InventoryResultCode.Forbidden, (await taxonomy.SetHostingRuleAsync(Principal(subject), rule, false, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetHostingRuleAsync(principal, rule, false, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetHostingRuleAsync(principal, rule, true, default)).Code);
        Assert.Equal(InventoryResultCode.Conflict, (await graph.CreateAsync(principal, host.Id,
            new(hosted.Id), default)).Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, host.Id, "Manual", Guid.Empty,
                (short)HealthStatus.Outage, default)).Code);
        Assert.Equal("Healthy", (await Nodes(db).GetAsync(principal, hosted.Id, default))!.Details!.EffectiveStatus);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetApprovalAsync(principal, consumer.Id, hard.Id!.Value,
                (short)DependencyApprovalStatus.Approved, default)).Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetApprovalAsync(principal, hosted.Id, hostedOn.Id!.Value,
                (short)DependencyApprovalStatus.Approved, default)).Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, provider.Id, "Manual", Guid.Empty,
                (short)HealthStatus.Outage, default)).Code);
        var nodes = Nodes(db);
        Assert.Equal("Outage", (await nodes.GetAsync(principal, consumer.Id, default))!.Details!.EffectiveStatus);
        Assert.Equal("Outage", (await nodes.GetAsync(principal, hosted.Id, default))!.Details!.EffectiveStatus);
    }

    [Fact]
    public async Task HostingRequiresReadAccessAndRulesCanBeManagedByAdministrators()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Hosting org {Guid.NewGuid():N}" };
        var user = new User { DisplayName = "Hosting user", ExternalSubjectId = subject };
        var group = new Group { Name = "Hosting group", OrgUnitId = org.Id };
        var hostType = new ComponentOption { Group = "component_type", Name = $"Host {Guid.NewGuid():N}", IsActive = true };
        var hostedType = new ComponentOption { Group = "component_type", Name = $"Hosted {Guid.NewGuid():N}", IsActive = true };
        var host = NewNode(org.Id);
        var hosted = NewNode(org.Id);
        host.ComponentTypeId = hostType.Id;
        hosted.ComponentTypeId = hostedType.Id;
        db.AddRange(org, user, group, hostType, hostedType, host, hosted,
            new GroupMember { GroupId = group.Id, UserId = user.Id },
            new NodeGroupPermission { NodeId = host.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Reference },
            new NodeGroupPermission { NodeId = hosted.Id, GroupId = group.Id, AccessLevel = NodeAccessLevel.Write });
        await db.SaveChangesAsync();
        var auth = new NodeAuthorizationService(db);
        var taxonomy = new InventoryTaxonomyService(db, auth, new InventoryMutationLock(db), new InventoryAuditService(db, auth));
        var rule = new HostingTypeRuleResponse(hostType.Id, hostedType.Id);
        var admin = Principal(subject, "SystemAdmin");
        var partner = Principal(subject);
        Assert.Equal(InventoryResultCode.Forbidden, (await taxonomy.SetHostingRuleAsync(partner, rule, true, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetHostingRuleAsync(admin, rule, true, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetHostingRuleAsync(admin, rule, false, default)).Code);
        var graph = Graph(db);
        var request = new CreateDependencyRequest(host.Id, 1, (short)DependencyRelationshipType.HostedOn);
        Assert.Equal(InventoryResultCode.Forbidden, (await graph.CreateAsync(partner, hosted.Id, request, default)).Code);
        var permission = await db.NodeGroupPermissions.SingleAsync(item => item.NodeId == host.Id);
        permission.AccessLevel = NodeAccessLevel.Read;
        await db.SaveChangesAsync();
        var created = await graph.CreateAsync(partner, hosted.Id, request, default);
        Assert.Equal(InventoryResultCode.Success, created.Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetApprovalAsync(admin, hosted.Id, created.Id!.Value, 1, default)).Code);
        permission.AccessLevel = NodeAccessLevel.Reference;
        await db.SaveChangesAsync();
        Assert.Null(Assert.Single((await graph.ListForNodeAsync(partner, hosted.Id, default))!).RelationshipType);
        Assert.Null(Assert.Single((await graph.GetMapAsync(partner, default))!.Edges,
            edge => edge.Id == created.Id).RelationshipType);
        permission.AccessLevel = NodeAccessLevel.Read;
        await db.SaveChangesAsync();
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetHostingRuleAsync(admin, rule, true, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await taxonomy.SetHostingRuleAsync(admin, rule, false, default)).Code);
        var nodeService = Nodes(db);
        var details = (await nodeService.GetAsync(admin, hosted.Id, default))!.Details!;
        var update = new UpdateNodeRequest(details.RowVersion, details.Name, 1, 1, 1,
            details.PublicDisplayName, details.Description, details.ServiceUrl, details.DocumentationUrl,
            details.KnowledgebaseUrl, details.CodeRepoUrl, [], details.ComponentMetadata! with { ComponentTypeId = hostType.Id });
        Assert.Equal(InventoryResultCode.Success, (await nodeService.UpdateAsync(admin, hosted.Id, update, default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.RemoveAsync(partner, hosted.Id, created.Id!.Value, default)).Code);
    }

    [Fact]
    public async Task ApplyingHostingDefaultsRequiresAdminAndAnUnchangedExplicitSelection()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Hosting reconciliation {Guid.NewGuid():N}" };
        var user = new User { DisplayName = "Hosting administrator", ExternalSubjectId = subject };
        var host = NewNode(org.Id);
        var hosted = NewNode(org.Id);
        host.ComponentTypeId = (await db.ComponentOptions.SingleAsync(option => option.Group == "component_type" && option.Name == "Server")).Id;
        hosted.ComponentTypeId = (await db.ComponentOptions.SingleAsync(option => option.Group == "component_type" && option.Name == "Database")).Id;
        db.AddRange(org, user, host, hosted);
        await db.SaveChangesAsync();
        var graph = Graph(db);
        var admin = Principal(subject, "SystemAdmin");
        var partner = Principal(subject);
        var created = await graph.CreateAsync(admin, hosted.Id, new(host.Id), default);
        Assert.Equal(InventoryResultCode.Success, created.Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetApprovalAsync(admin, hosted.Id, created.Id!.Value, 1, default)).Code);
        Assert.Null(await graph.ListHostingDefaultCandidatesAsync(partner, default));
        var candidate = Assert.Single((await graph.ListHostingDefaultCandidatesAsync(admin, default))!, item => item.Id == created.Id);
        var selected = new ApplyHostingDefaultsRequest([new(candidate.Id, candidate.RowVersion)]);
        Assert.Equal(InventoryResultCode.Forbidden, (await graph.ApplyHostingDefaultsAsync(partner, selected, default)).Code);
        Assert.Equal(InventoryResultCode.Conflict, (await graph.ApplyHostingDefaultsAsync(admin,
            new([new(candidate.Id, candidate.RowVersion + 1)]), default)).Code);
        Assert.Equal(InventoryResultCode.Success, (await graph.ApplyHostingDefaultsAsync(admin, selected, default)).Code);
        var updated = Assert.Single((await graph.ListForNodeAsync(admin, hosted.Id, default))!, item => item.Id == created.Id);
        Assert.Equal((short)DependencyRelationshipType.HostedOn, updated.RelationshipType);
        Assert.Equal((short)DependencyApprovalStatus.Approved, updated.ApprovalStatus);
        Assert.DoesNotContain((await graph.ListHostingDefaultCandidatesAsync(admin, default))!, item => item.Id == created.Id);
        Assert.Contains(await db.InventoryAuditRecords.ToListAsync(),
            item => item.Action == "dependency.hosting-default" && item.RelatedId == created.Id);
    }

    [Fact]
    public async Task EditingDependencyResetsApprovalChecksCyclesAndRejectsStaleOrUnauthorizedWrites()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Dependency edit test" };
        var admin = new User { DisplayName = "Graph administrator", ExternalSubjectId = subject };
        var provider = NewNode(org.Id);
        var replacementProvider = NewNode(org.Id);
        var consumer = NewNode(org.Id);
        var downstream = NewNode(org.Id);
        consumer.Name = $"Consumer {Guid.NewGuid():N}";
        downstream.Name = "Downstream";
        db.AddRange(org, admin, provider, replacementProvider, consumer, downstream);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var edge = await graph.CreateAsync(principal, consumer.Id,
            new(provider.Id, (short)DependencySeverity.Soft, EncryptionRequirement: "  Required  "), default);
        Assert.Equal(InventoryResultCode.Success, edge.Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetApprovalAsync(principal, consumer.Id, edge.Id!.Value,
                (short)DependencyApprovalStatus.Approved, default)).Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetStatusSourceAsync(principal, provider.Id, "Manual", Guid.Empty,
                (short)HealthStatus.Outage, default)).Code);
        var approvedEdge = Assert.Single((await graph.ListForNodeAsync(principal, consumer.Id, default))!);

        var unchanged = new UpdateDependencyRequest(approvedEdge.RowVersion, provider.Id,
            (short)DependencySeverity.Soft, (short)DependencyRelationshipType.DependsOn,
            (short)DependencyRequestDirection.None, "", "", null);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.UpdateAsync(principal, consumer.Id, edge.Id.Value, unchanged, default)).Code);
        var unchangedEdge = Assert.Single((await graph.ListForNodeAsync(principal, consumer.Id, default))!);
        Assert.Equal((short)DependencyApprovalStatus.Approved, unchangedEdge.ApprovalStatus);
        Assert.Equal(approvedEdge.RowVersion, unchangedEdge.RowVersion);
        Assert.Equal("Required", unchangedEdge.EncryptionRequirement);
        Assert.Equal(InventoryResultCode.Invalid, (await graph.UpdateAsync(principal, consumer.Id, edge.Id.Value,
            unchanged with { EncryptionRequirement = new string('a', 81) }, default)).Code);

        var update = new UpdateDependencyRequest(approvedEdge.RowVersion, replacementProvider.Id,
            (short)DependencySeverity.Hard, (short)DependencyRelationshipType.DependsOn,
            (short)DependencyRequestDirection.None, "Updated provider", null, null);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.UpdateAsync(principal, consumer.Id, edge.Id.Value, update, default)).Code);
        var editedEdge = Assert.Single((await graph.ListForNodeAsync(principal, consumer.Id, default))!);
        Assert.Equal(replacementProvider.Id, editedEdge.ProviderNodeId);
        Assert.Equal((short)DependencyApprovalStatus.ProposedByDept, editedEdge.ApprovalStatus);
        Assert.Equal("Updated provider", editedEdge.Notes);
        Assert.Null(editedEdge.EncryptionRequirement);
        Assert.Equal("Healthy", (await Nodes(db).GetAsync(principal, consumer.Id, default))!.Details!.EffectiveStatus);

        Assert.Equal(InventoryResultCode.Conflict,
            (await graph.UpdateAsync(principal, consumer.Id, edge.Id.Value, update, default)).Code);
        Assert.Equal(InventoryResultCode.NotFound,
            (await graph.UpdateAsync(Principal(Guid.NewGuid().ToString()), consumer.Id, edge.Id.Value,
                update with { RowVersion = editedEdge.RowVersion }, default)).Code);

        var downstreamEdge = await graph.CreateAsync(principal, downstream.Id, new(consumer.Id), default);
        Assert.Equal(InventoryResultCode.Success, downstreamEdge.Code);
        var cycleUpdate = update with
        {
            RowVersion = editedEdge.RowVersion,
            ProviderNodeId = downstream.Id
        };
        Assert.Equal(InventoryResultCode.Conflict,
            (await graph.UpdateAsync(principal, consumer.Id, edge.Id.Value, cycleUpdate, default)).Code);
    }

    [Fact]
    public async Task DependencyCyclesAreRejectedAndActiveEdgesBlockEveryRetirementPath()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Graph lifecycle test" };
        var admin = new User { DisplayName = "Graph administrator", ExternalSubjectId = subject };
        var provider = NewNode(org.Id);
        var consumer = NewNode(org.Id);
        consumer.Name = $"Consumer {Guid.NewGuid():N}";
        db.AddRange(org, admin, provider, consumer);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var nodes = Nodes(db);
        var edge = await graph.CreateAsync(principal, consumer.Id, new(provider.Id), default);
        Assert.Equal(InventoryResultCode.Success, edge.Code);
        Assert.Equal(InventoryResultCode.Conflict,
            (await graph.CreateAsync(principal, provider.Id, new(consumer.Id), default)).Code);

        var details = (await nodes.GetAsync(principal, provider.Id, default))!.Details!;
        Assert.Equal(InventoryResultCode.Conflict,
            (await nodes.RetireAsync(principal, provider.Id, new(details.RowVersion), default)).Code);
        Assert.Equal(InventoryResultCode.Conflict,
            (await nodes.UpdateAsync(principal, provider.Id,
                new(details.RowVersion, details.Name, 1, 3, 1, null, null, null, null, null, null, []), default)).Code);

        Assert.Equal(InventoryResultCode.Success,
            (await graph.RemoveAsync(principal, consumer.Id, edge.Id!.Value, default)).Code);
        db.ChangeTracker.Clear();
        details = (await nodes.GetAsync(principal, provider.Id, default))!.Details!;
        Assert.Equal(InventoryResultCode.Success,
            (await nodes.RetireAsync(principal, provider.Id, new(details.RowVersion), default)).Code);
    }

    [Fact]
    public async Task ConcurrentInverseDependencyWritesCannotCreateCycle()
    {
        await using var setup = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = "Concurrent graph test" };
        var admin = new User { DisplayName = "Graph administrator", ExternalSubjectId = subject };
        var first = NewNode(org.Id);
        var second = NewNode(org.Id);
        second.Name = "Second concurrent node";
        setup.AddRange(org, admin, first, second);
        await setup.SaveChangesAsync();

        await using var left = CreateContext();
        await using var right = CreateContext();
        var principal = Principal(subject, "SystemAdmin");
        var results = await Task.WhenAll(
            Graph(left).CreateAsync(principal, second.Id, new(first.Id), default),
            Graph(right).CreateAsync(principal, first.Id, new(second.Id), default));
        Assert.Single(results, result => result.Code == InventoryResultCode.Success);
        Assert.Single(results, result => result.Code == InventoryResultCode.Conflict);
    }

    private static Node NewNode(Guid orgId) => new()
    {
        OrgUnitId = orgId, Name = $"Restricted node {Guid.NewGuid():N}", ArchitectureLayer = ArchitectureLayer.ApplicationProcess,
        NodeKind = NodeKind.UserApplication, Environment = EnvironmentType.Prod, LifecycleStage = LifecycleStage.Active,
        CriticalityTier = CriticalityTier.Tier1MissionCritical, Description = "Sensitive details",
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
    };
}
