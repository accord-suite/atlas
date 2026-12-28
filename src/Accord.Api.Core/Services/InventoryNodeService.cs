using System.Data;
using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public enum InventoryResultCode { Success, Invalid, Forbidden, NotFound, Conflict }
public sealed record InventoryResult(InventoryResultCode Code, string? Error = null, Guid? Id = null);
public sealed record NodeReadResult(NodeReferenceResponse? Reference, NodeDetailsResponse? Details);

public class InventoryNodeService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock,
    InventoryAuditService audit, InventoryProfileService profiles, InventoryTaxonomyService taxonomy,
    InventoryGraphService graph)
{
    public virtual async Task<IReadOnlyList<NodeReferenceResponse>?> ListAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var privileged = principal.IsInRole("SystemAdmin") || principal.IsInRole("IncidentAdmin") ||
                         principal.IsInRole("ServiceDesk") || principal.IsInRole("GovernanceAdmin");
        var nodes = await (from node in db.Nodes.AsNoTracking()
                           join org in db.OrgUnits.AsNoTracking() on node.OrgUnitId equals org.Id
                           where privileged || node.VisibilityTier == VisibilityTier.Internal ||
                                 node.VisibilityTier == VisibilityTier.Public ||
                                 (from permission in db.NodeGroupPermissions.AsNoTracking()
                                  join grp in db.Groups.AsNoTracking() on permission.GroupId equals grp.Id
                                  join groupOrg in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals groupOrg.Id
                                  join member in db.GroupMembers.AsNoTracking() on grp.Id equals member.GroupId
                                  where permission.NodeId == node.Id && member.UserId == userId.Value
                                  select permission.NodeId).Any()
                           orderby node.Name, node.Id
                           select new { node.Id, node.Name, node.NodeKind }).ToListAsync(cancellationToken);
        var nodeIds = nodes.Select(node => node.Id).ToArray();
        var statuses = await db.NodeStatuses.AsNoTracking().Where(status => status.IsEffective &&
                status.EffectiveTo == null && nodeIds.Contains(status.NodeId))
            .ToDictionaryAsync(status => status.NodeId, status => status.Status, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return nodes.Select(node => new NodeReferenceResponse(node.Id, node.Name, node.NodeKind.ToString(),
            statuses.GetValueOrDefault(node.Id, HealthStatus.Healthy).ToString())).ToArray();
    }

    public virtual async Task<IReadOnlyList<NodeReferenceResponse>?> ListOwnedAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var ownedNodeIds = await db.NodeOwners.AsNoTracking().Where(owner => owner.UserId == userId.Value)
            .Select(owner => owner.NodeId).ToHashSetAsync(cancellationToken);
        var visibleNodes = await ListAsync(principal, cancellationToken);
        return visibleNodes?.Where(node => ownedNodeIds.Contains(node.Id)).ToArray();
    }

    public virtual async Task<IReadOnlyList<InventoryListItemResponse>?> ListInventoryAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var visible = await authorization.VisibleNodes(principal, userId.Value)
            .OrderBy(node => node.Name).ThenBy(node => node.Id).ToListAsync(cancellationToken);
        var ids = visible.Select(node => node.Id).ToArray();
        var readableIds = visible.Where(node => node.CanRead).Select(node => node.Id).ToArray();
        var statuses = await db.NodeStatuses.AsNoTracking()
            .Where(status => status.IsEffective && status.EffectiveTo == null && ids.Contains(status.NodeId))
            .ToDictionaryAsync(status => status.NodeId, status => status.Status, cancellationToken);
        var details = await (from node in db.Nodes.AsNoTracking()
                             join org in db.OrgUnits.AsNoTracking() on node.OrgUnitId equals org.Id
                             where readableIds.Contains(node.Id)
                             select new { node.Id, Organization = org.Name, node.Environment, node.LifecycleStage })
            .ToDictionaryAsync(node => node.Id, cancellationToken);
        var ownerRows = await (from owner in db.NodeOwners.AsNoTracking()
                               join user in db.Users.AsNoTracking() on owner.UserId equals user.Id
                               where readableIds.Contains(owner.NodeId)
                               orderby user.DisplayName
                               select new { owner.NodeId, user.DisplayName }).ToListAsync(cancellationToken);
        var owners = ownerRows.GroupBy(row => row.NodeId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(row => row.DisplayName).ToArray());
        var result = visible.Select(node =>
        {
            details.TryGetValue(node.Id, out var detail);
            return new InventoryListItemResponse(node.Id, node.Name, node.NodeKind.ToString(),
                statuses.GetValueOrDefault(node.Id, HealthStatus.Healthy).ToString(),
                detail?.Organization, detail?.Environment.ToString(), detail?.LifecycleStage.ToString(),
                detail is null ? null : owners.GetValueOrDefault(node.Id, []));
        }).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public virtual async Task<IReadOnlyList<OperationalNodeResponse>?> ListOperationalAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var references = await ListAsync(principal, cancellationToken);
        if (references is null) return null;
        var nodeIds = references.Select(node => node.Id).ToArray();
        if (nodeIds.Length == 0) return [];

        var readableNodeIds = await ReadableNodeIdsAsync(principal, userId.Value, nodeIds, cancellationToken);

        var details = await db.Nodes.AsNoTracking().Where(node => readableNodeIds.Contains(node.Id))
            .Select(node => new { node.Id, node.KnowledgebaseUrl, node.CriticalityTier })
            .ToDictionaryAsync(node => node.Id, cancellationToken);
        var profiles = await db.ApplicationProfiles.AsNoTracking()
            .Where(profile => readableNodeIds.Contains(profile.NodeId))
            .ToDictionaryAsync(profile => profile.NodeId, cancellationToken);
        var sublayers = await db.ComponentProfiles.AsNoTracking()
            .Where(profile => readableNodeIds.Contains(profile.NodeId))
            .ToDictionaryAsync(profile => profile.NodeId, profile => profile.TechnologySublayer, cancellationToken);
        var owners = await (from owner in db.NodeOwners.AsNoTracking()
                            join user in db.Users.AsNoTracking() on owner.UserId equals user.Id
                            where readableNodeIds.Contains(owner.NodeId)
                            orderby user.DisplayName
                            select new { owner.NodeId, Owner = new NodeOwnerResponse(
                                user.Id, user.DisplayName, user.Email, (short)owner.OwnerType) })
            .ToListAsync(cancellationToken);
        var ownersByNode = owners.GroupBy(row => row.NodeId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<NodeOwnerResponse>)group.Select(row => row.Owner).ToArray());
        var directStatuses = await db.NodeStatuses.AsNoTracking()
            .Where(status => nodeIds.Contains(status.NodeId) && !status.IsEffective && status.EffectiveTo == null)
            .GroupBy(status => status.NodeId)
            .Select(group => new { NodeId = group.Key, Status = group.Max(status => status.Status) })
            .ToDictionaryAsync(row => row.NodeId, row => row.Status, cancellationToken);

        return references.Select(reference =>
        {
            if (!readableNodeIds.Contains(reference.Id))
                return new OperationalNodeResponse(reference.Id, reference.Name, reference.NodeKind, null,
                    reference.EffectiveStatus, null, null, null, null, null);
            profiles.TryGetValue(reference.Id, out var profile);
            details.TryGetValue(reference.Id, out var detail);
            directStatuses.TryGetValue(reference.Id, out var directStatus);
            return new OperationalNodeResponse(reference.Id, reference.Name, reference.NodeKind,
                (directStatus).ToString(), reference.EffectiveStatus,
                detail?.KnowledgebaseUrl, profile?.TicketCategoryQueue,
                profile?.SupportTier, profile?.Aliases, ownersByNode.GetValueOrDefault(reference.Id, []),
                (short?)sublayers.GetValueOrDefault(reference.Id), (short?)detail?.CriticalityTier);
        }).ToArray();
    }

    public virtual async Task<IReadOnlyList<DirectoryNodeResponse>?> ListDirectoryAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var operational = await ListOperationalAsync(principal, cancellationToken);
        if (operational is null) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var items = operational.Where(node => node.NodeKind is "UserApplication" or "AutomatedProcess").ToArray();
        var itemIds = items.Select(node => node.Id).ToArray();
        var visible = await authorization.VisibleNodes(principal, userId.Value)
            .Where(node => itemIds.Contains(node.Id))
            .ToDictionaryAsync(node => node.Id, node => node.CanRead, cancellationToken);
        var readable = items.Where(node => node.DirectStatus is not null && visible.GetValueOrDefault(node.Id))
            .Select(node => node.Id).ToHashSet();
        var readableIds = readable.ToArray();
        var applications = await db.ApplicationProfiles.AsNoTracking()
            .Where(profile => readableIds.Contains(profile.NodeId))
            .ToDictionaryAsync(profile => profile.NodeId, cancellationToken);
        var integrations = await db.IntegrationProfiles.AsNoTracking()
            .Where(profile => readableIds.Contains(profile.NodeId))
            .ToDictionaryAsync(profile => profile.NodeId, cancellationToken);
        var vendorIds = applications.Values.Select(profile => profile.VendorId).OfType<Guid>().Distinct().ToArray();
        var vendors = await db.Vendors.AsNoTracking().Where(vendor => vendorIds.Contains(vendor.Id))
            .ToDictionaryAsync(vendor => vendor.Id, vendor => vendor.Name, cancellationToken);

        var result = items.Where(node => visible.ContainsKey(node.Id)).Select(node =>
        {
            if (!readable.Contains(node.Id))
                return new DirectoryNodeResponse(node.Id, node.Name, node.NodeKind, node.EffectiveStatus,
                    null, null, null, null, null);
            applications.TryGetValue(node.Id, out var application);
            integrations.TryGetValue(node.Id, out var integration);
            return new DirectoryNodeResponse(node.Id, node.Name, node.NodeKind, node.EffectiveStatus,
                true, node.Aliases, node.TicketCategoryQueue,
                application is null ? null : new DirectoryApplicationProfile(
                    application.TargetState, application.VendorId is Guid vendorId ? vendors.GetValueOrDefault(vendorId) : null,
                    application.HasSupportContract, application.WafEnabled, application.InternetFacing,
                    application.DataResidency),
                integration is null ? null : new DirectoryIntegrationProfile(
                    integration.InterfaceType, integration.Direction, integration.Frequency, integration.Volume,
                    integration.DataFormat, integration.SlaWindow));
        }).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<HashSet<Guid>> ReadableNodeIdsAsync(
        ClaimsPrincipal principal, Guid userId, Guid[] nodeIds, CancellationToken cancellationToken)
    {
        var privileged = principal.IsInRole("SystemAdmin") || principal.IsInRole("IncidentAdmin") ||
                         principal.IsInRole("ServiceDesk") || principal.IsInRole("GovernanceAdmin");
        return privileged
            ? nodeIds.ToHashSet()
            : await (from node in db.Nodes.AsNoTracking()
                     join nodeOrg in db.OrgUnits.AsNoTracking() on node.OrgUnitId equals nodeOrg.Id
                     where nodeIds.Contains(node.Id) &&
                           (node.VisibilityTier == VisibilityTier.Internal || node.VisibilityTier == VisibilityTier.Public ||
                            (from permission in db.NodeGroupPermissions.AsNoTracking()
                             join ownerGroup in db.Groups.AsNoTracking() on permission.GroupId equals ownerGroup.Id
                             join groupOrg in db.OrgUnits.AsNoTracking() on ownerGroup.OrgUnitId equals groupOrg.Id
                             join member in db.GroupMembers.AsNoTracking() on ownerGroup.Id equals member.GroupId
                             where permission.NodeId == node.Id && member.UserId == userId &&
                                   permission.AccessLevel >= NodeAccessLevel.Read
                             select permission.NodeId).Any())
                     select node.Id).ToHashSetAsync(cancellationToken);
    }

    public virtual async Task<NodeReadResult?> GetAsync(ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return null;
        NodeReadResult result;
        if (access == NodeAccessLevel.Reference)
        {
            var node = await db.Nodes.AsNoTracking().Where(item => item.Id == id)
                .Select(item => new { item.Id, item.Name, item.NodeKind }).SingleAsync(cancellationToken);
            var effective = await graph.GetEffectiveStatusAsync(id, cancellationToken);
            result = new(new NodeReferenceResponse(node.Id, node.Name, node.NodeKind.ToString(), effective.ToString()), null);
        }
        else
        {
            var node = await db.Nodes.AsNoTracking().Where(item => item.Id == id)
                .Select(item => new { item.Id, item.Name, item.NodeKind, item.OrgUnitId, item.Environment,
                    item.LifecycleStage, item.CriticalityTier, item.VisibilityTier, item.PublicDisplayName,
                    item.Description, item.ServiceUrl, item.DocumentationUrl, item.KnowledgebaseUrl, item.CodeRepoUrl,
                    item.RowVersion, item.CustomAttributes })
                .SingleAsync(cancellationToken);
            var owners = await (from owner in db.NodeOwners.AsNoTracking()
                                join user in db.Users.AsNoTracking() on owner.UserId equals user.Id
                                where owner.NodeId == id
                                orderby user.DisplayName
                                select new NodeOwnerResponse(user.Id, user.DisplayName, user.Email, (short)owner.OwnerType))
                .ToListAsync(cancellationToken);
            var direct = await graph.GetDirectStatusAsync(id, cancellationToken);
            var effective = await graph.GetEffectiveStatusAsync(id, cancellationToken);
            result = new(null, new NodeDetailsResponse(node.Id, node.Name, node.NodeKind.ToString(),
                direct.ToString(), effective.ToString(), node.OrgUnitId,
                node.Environment.ToString(), node.LifecycleStage.ToString(), node.CriticalityTier.ToString(),
                node.VisibilityTier.ToString(), node.PublicDisplayName, node.Description, node.ServiceUrl,
                node.DocumentationUrl, node.KnowledgebaseUrl, node.CodeRepoUrl, node.RowVersion, access.Value.ToString(), owners,
                await profiles.ReadAsync(id, node.NodeKind, cancellationToken),
                await taxonomy.ReadTagsAsync(id, cancellationToken), node.CustomAttributes.RootElement.Clone()));
        }
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public virtual async Task<InventoryResult> CreateAsync(
        ClaimsPrincipal principal, CreateNodeRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return new(InventoryResultCode.Invalid, "Name is required and must be at most 200 characters.");
        if (!Enum.IsDefined(typeof(NodeKind), request.NodeKind) ||
            !Enum.IsDefined(typeof(EnvironmentType), request.Environment) ||
            !Enum.IsDefined(typeof(LifecycleStage), request.LifecycleStage) ||
            !Enum.IsDefined(typeof(CriticalityTier), request.CriticalityTier) ||
            !Enum.IsDefined(typeof(DependencySeverity), request.UpstreamSeverity) ||
            !Enum.IsDefined(typeof(DependencyRelationshipType), request.UpstreamRelationshipType))
            return new(InventoryResultCode.Invalid, "Select valid node attributes.");
        var kind = (NodeKind)request.NodeKind;
        var layer = kind switch
        {
            NodeKind.TechComponent => ArchitectureLayer.Technology,
            NodeKind.UserApplication or NodeKind.AutomatedProcess or NodeKind.ManualProcess => ArchitectureLayer.ApplicationProcess,
            NodeKind.BusinessService or NodeKind.BusinessCapability => ArchitectureLayer.Business,
            _ => throw new InvalidOperationException("Unexpected node kind.")
        };
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.CanCreateAsync(principal, request.OrgUnitId, request.OwnerGroupId, layer, cancellationToken))
            return new(InventoryResultCode.Forbidden, "You cannot create a node for this organization and owner group.");
        var now = DateTimeOffset.UtcNow;
        var node = new Node
        {
            Name = name,
            NodeKind = kind,
            ArchitectureLayer = layer,
            OrgUnitId = request.OrgUnitId,
            Environment = (EnvironmentType)request.Environment,
            LifecycleStage = (LifecycleStage)request.LifecycleStage,
            CriticalityTier = (CriticalityTier)request.CriticalityTier,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Nodes.Add(node);
        if (request.OwnerGroupId is Guid ownerGroupId)
            db.NodeGroupPermissions.Add(new NodeGroupPermission { NodeId = node.Id, GroupId = ownerGroupId, AccessLevel = NodeAccessLevel.Owner });
        await audit.RecordAsync(principal, node.Id, "node.create", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (request.UpstreamProviderId is Guid providerId)
        {
            var dependency = await graph.CreateForNewNodeAsync(principal, node.Id,
                new CreateDependencyRequest(providerId, request.UpstreamSeverity, request.UpstreamRelationshipType),
                cancellationToken);
            if (dependency.Code != InventoryResultCode.Success) return dependency;
        }
        else
        {
            await graph.RecomputeStatusesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: node.Id);
    }

    public virtual async Task<InventoryOptionsResponse?> GetOptionsAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var isAdmin = principal.IsInRole("SystemAdmin");
        var groups = await (from grp in db.Groups.AsNoTracking()
                            join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                            where isAdmin || (grp.CanCreateNodes && db.GroupMembers.Any(m => m.GroupId == grp.Id && m.UserId == userId.Value))
                            orderby org.Name, grp.Name
                            select new InventoryGroupOption(grp.Id, grp.Name, org.Id, org.Name))
            .ToListAsync(cancellationToken);
        var orgIds = groups.Select(group => group.OrgUnitId).Distinct().ToArray();
        var orgs = await db.OrgUnits.AsNoTracking().Where(org => isAdmin || orgIds.Contains(org.Id))
            .OrderBy(org => org.Name).Select(org => new InventoryOrgOption(org.Id, org.Name)).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(groups, orgs);
    }

    public virtual async Task<IReadOnlyList<InventoryUserOption>?> GetOwnerOptionsAsync(
        ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null || access < NodeAccessLevel.Write) return null;
        var users = await db.Users.AsNoTracking().OrderBy(user => user.DisplayName)
            .Select(user => new InventoryUserOption(user.Id, user.DisplayName)).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return users;
    }

    public virtual async Task<InventoryResult> UpdateAsync(
        ClaimsPrincipal principal, Guid id, UpdateNodeRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || request.RowVersion is null ||
            request.Environment is null || !Enum.IsDefined(typeof(EnvironmentType), request.Environment.Value) ||
            request.LifecycleStage is null || !Enum.IsDefined(typeof(LifecycleStage), request.LifecycleStage.Value) ||
            request.CriticalityTier is null || !Enum.IsDefined(typeof(CriticalityTier), request.CriticalityTier.Value) ||
            request.PublicDisplayName?.Length > 200 || request.ServiceUrl?.Length > 300 ||
            request.DocumentationUrl?.Length > 300 || request.KnowledgebaseUrl?.Length > 300 || request.CodeRepoUrl?.Length > 300 ||
            request.Owners is null || request.Owners.Any(owner => owner is null || !Enum.IsDefined(typeof(NodeOwnerType), owner.OwnerType)) ||
            request.Owners.Distinct().Count() != request.Owners.Count)
            return new(InventoryResultCode.Invalid, "Provide valid node attributes, owners, and a version.");

        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden, "Write access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        if (node.RowVersion != request.RowVersion.Value)
            return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving.");
        var wasPublic = IsPublicProductionNode(node.VisibilityTier, node.Environment, node.LifecycleStage, node.PublicDisplayName);
        var willBePublic = IsPublicProductionNode(node.VisibilityTier, (EnvironmentType)request.Environment.Value,
            (LifecycleStage)request.LifecycleStage.Value, request.PublicDisplayName);
        var publicDataChanged = node.Environment != (EnvironmentType)request.Environment.Value ||
                                node.LifecycleStage != (LifecycleStage)request.LifecycleStage.Value ||
                                node.PublicDisplayName != request.PublicDisplayName;
        if (access < NodeAccessLevel.Owner && (node.LifecycleStage == LifecycleStage.Retired ||
            request.LifecycleStage.Value == (short)LifecycleStage.Retired))
            return new(InventoryResultCode.Forbidden, "Owner access is required to change retirement.");
        if (request.LifecycleStage.Value == (short)LifecycleStage.Retired &&
            node.LifecycleStage != LifecycleStage.Retired && await graph.HasActiveDependenciesAsync(id, cancellationToken))
            return new(InventoryResultCode.Conflict, "Remove active dependencies before retiring this node.");
        var userIds = request.Owners.Select(owner => owner.UserId).Distinct().ToArray();
        if (await db.Users.CountAsync(user => userIds.Contains(user.Id), cancellationToken) != userIds.Length)
            return new(InventoryResultCode.Invalid, "Select active owners.");
        node.Name = name;
        node.Environment = (EnvironmentType)request.Environment.Value;
        node.LifecycleStage = (LifecycleStage)request.LifecycleStage.Value;
        node.CriticalityTier = (CriticalityTier)request.CriticalityTier.Value;
        node.PublicDisplayName = request.PublicDisplayName;
        node.Description = request.Description;
        node.ServiceUrl = request.ServiceUrl;
        node.DocumentationUrl = request.DocumentationUrl;
        node.KnowledgebaseUrl = request.KnowledgebaseUrl;
        node.CodeRepoUrl = request.CodeRepoUrl;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        var existing = await (from owner in db.NodeOwners
                              join user in db.Users on owner.UserId equals user.Id
                              where owner.NodeId == id select owner).ToListAsync(cancellationToken);
        foreach (var owner in existing.Where(owner => !request.Owners.Contains(new OwnerAssignment(owner.UserId, (short)owner.OwnerType))))
            db.NodeOwners.Remove(owner);
        foreach (var owner in request.Owners.Where(owner => !existing.Any(item => item.UserId == owner.UserId && (short)item.OwnerType == owner.OwnerType)))
            db.NodeOwners.Add(new NodeOwner { NodeId = id, UserId = owner.UserId, OwnerType = (NodeOwnerType)owner.OwnerType });
        await audit.RecordAsync(principal, id, "node.edit", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving."); }
        if ((wasPublic || willBePublic) && publicDataChanged)
            await graph.QueuePublicStatusPublicationAsync("public-inventory-changed", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> RetireAsync(
        ClaimsPrincipal principal, Guid id, RetireNodeRequest request, CancellationToken cancellationToken)
    {
        if (request.RowVersion is null) return new(InventoryResultCode.Invalid, "A version is required.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Owner) return new(InventoryResultCode.Forbidden, "Owner access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        if (node.RowVersion != request.RowVersion.Value)
            return new(InventoryResultCode.Conflict, "This node changed. Reload it before retiring.");
        if (await graph.HasActiveDependenciesAsync(id, cancellationToken))
            return new(InventoryResultCode.Conflict, "Remove active dependencies before retiring this node.");
        var wasPublic = IsPublicProductionNode(node.VisibilityTier, node.Environment, node.LifecycleStage, node.PublicDisplayName);
        node.LifecycleStage = LifecycleStage.Retired;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordAsync(principal, id, "node.retire", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before retiring."); }
        if (wasPublic)
            await graph.QueuePublicStatusPublicationAsync("public-inventory-changed", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> RenameAsync(
        ClaimsPrincipal principal, Guid id, string? name, CancellationToken cancellationToken)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 200)
            return new(InventoryResultCode.Invalid, "Name is required and must be at most 200 characters.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden, "Write access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        node.Name = trimmed;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordAsync(principal, id, "node.rename", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> SetVisibilityAsync(
        ClaimsPrincipal principal, Guid id, short? visibility, CancellationToken cancellationToken, uint? rowVersion = null)
    {
        if (visibility is null || !Enum.IsDefined(typeof(VisibilityTier), visibility.Value))
            return new(InventoryResultCode.Invalid, "Select a valid visibility tier.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Owner) return new(InventoryResultCode.Forbidden, "Owner access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        if (rowVersion is not null && node.RowVersion != rowVersion)
            return new(InventoryResultCode.Conflict, "This node changed. Reload it before changing visibility.");
        var wasPublic = IsPublicProductionNode(node.VisibilityTier, node.Environment, node.LifecycleStage, node.PublicDisplayName);
        var willBePublic = IsPublicProductionNode((VisibilityTier)visibility.Value, node.Environment,
            node.LifecycleStage, node.PublicDisplayName);
        node.VisibilityTier = (VisibilityTier)visibility.Value;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordAsync(principal, id, "node.visibility", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before changing visibility."); }
        if (wasPublic != willBePublic)
            await graph.QueuePublicStatusPublicationAsync("public-inventory-changed", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> SetGroupAccessAsync(
        ClaimsPrincipal principal, Guid nodeId, Guid groupId, short? accessLevel, CancellationToken cancellationToken)
    {
        if (accessLevel is not null && !Enum.IsDefined(typeof(NodeAccessLevel), accessLevel.Value))
            return new(InventoryResultCode.Invalid, "Select a valid access level.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, nodeId, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Owner) return new(InventoryResultCode.Forbidden, "Owner access is required.");
        var groupExists = await (from grp in db.Groups.AsNoTracking()
                                 join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                                 where grp.Id == groupId select grp.Id).AnyAsync(cancellationToken);
        if (!groupExists) return new(InventoryResultCode.NotFound);
        var grant = await db.NodeGroupPermissions.SingleOrDefaultAsync(
            item => item.NodeId == nodeId && item.GroupId == groupId, cancellationToken);
        if (accessLevel is null && grant is not null) db.NodeGroupPermissions.Remove(grant);
        else if (accessLevel is not null && grant is null)
            db.NodeGroupPermissions.Add(new NodeGroupPermission { NodeId = nodeId, GroupId = groupId, AccessLevel = (NodeAccessLevel)accessLevel.Value });
        else if (accessLevel is not null && grant is not null) grant.AccessLevel = (NodeAccessLevel)accessLevel.Value;
        await audit.RecordAsync(principal, nodeId, accessLevel is null ? "node.grant.remove" : "node.grant.set", cancellationToken, groupId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    private static bool IsPublicProductionNode(
        VisibilityTier visibility, EnvironmentType environment, LifecycleStage lifecycle, string? publicDisplayName) =>
        visibility == VisibilityTier.Public && environment == EnvironmentType.Prod &&
        lifecycle == LifecycleStage.Active && !string.IsNullOrWhiteSpace(publicDisplayName);
}
