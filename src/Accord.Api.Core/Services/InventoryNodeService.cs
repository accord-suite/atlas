using System.Data;
using System.Net.Mail;
using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accord.Api.Core.Services;

public enum InventoryResultCode { Success, Invalid, Forbidden, NotFound, Conflict }
public sealed record InventoryResult(InventoryResultCode Code, string? Error = null, Guid? Id = null);
public sealed record NodeReadResult(NodeReferenceResponse? Reference, NodeDetailsResponse? Details);

public class InventoryNodeService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock,
    InventoryAuditService audit, InventoryProfileService profiles, InventoryTaxonomyService taxonomy,
    InventoryGraphService graph)
{
    private static readonly Guid DefaultActiveLifecycleOptionId = new("019b0000-0000-7000-8000-000000000001");
    public virtual async Task<IReadOnlyList<NodeReferenceResponse>?> ListAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var nodes = await authorization.VisibleNodes(principal, userId.Value)
            .OrderBy(node => node.Name).ThenBy(node => node.Id).ToListAsync(cancellationToken);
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
                             select new { node.Id, OrgUnitName = org.Name, node.Environment, node.LifecycleStage, node.LifecycleOptionId, node.NeedsApproval })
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
                detail?.OrgUnitName, detail?.Environment.ToString(), detail?.LifecycleStage.ToString(),
                detail is null ? null : owners.GetValueOrDefault(node.Id, []), detail?.LifecycleOptionId, detail?.NeedsApproval);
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
        var allReadableIds = await authorization.VisibleNodes(principal, userId.Value)
            .Where(node => node.CanRead).Select(node => node.Id).ToArrayAsync(cancellationToken);
        var impacts = await graph.GetStatusPageImpactsAsync(readableIds, allReadableIds, cancellationToken);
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
            return new DirectoryNodeResponse(node.Id, node.Name, node.NodeKind,
                InventoryGraphService.DisplayStatus(node.EffectiveStatus, impacts.GetValueOrDefault(node.Id)),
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
        var privileged = NodeAuthorizationService.IsInventoryManager(principal) || principal.IsInRole("IncidentAdmin") ||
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
                    item.RowVersion, item.CustomAttributes, item.ComponentTypeId, item.ManagementId, item.NeedsApproval,
                    item.SolutionTypeId, item.LifecycleOptionId, item.FitId, item.EnvironmentName, item.TechnicalContact })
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
                await taxonomy.ReadTagsAsync(id, cancellationToken), node.CustomAttributes.RootElement.Clone(),
                new ComponentMetadata(node.ComponentTypeId, node.ManagementId, node.SolutionTypeId,
                    node.LifecycleOptionId, node.FitId, node.EnvironmentName, node.TechnicalContact), node.NeedsApproval));
        }
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public virtual async Task<InventoryResult> CreateAsync(
        ClaimsPrincipal principal, CreateNodeRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 ||
            !ValidComponentUrl(request.ServiceUrl) || !ValidComponentUrl(request.DocumentationUrl) ||
            !ValidComponentUrl(request.CodeRepoUrl))
            return new(InventoryResultCode.Invalid, "Provide a name of at most 200 characters and valid HTTPS links of at most 300 characters.");
        if (!Enum.IsDefined(typeof(NodeKind), request.NodeKind) ||
            !Enum.IsDefined(typeof(EnvironmentType), request.Environment) ||
            !Enum.IsDefined(typeof(LifecycleStage), request.LifecycleStage) ||
            !Enum.IsDefined(typeof(CriticalityTier), request.CriticalityTier) ||
            !Enum.IsDefined(typeof(DependencySeverity), request.UpstreamSeverity) ||
            request.UpstreamRelationshipType != (short)DependencyRelationshipType.DependsOn)
            return new(InventoryResultCode.Invalid, "Select valid node attributes.");
        var kind = (NodeKind)request.NodeKind;
        var layer = LayerFor(kind);
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.CanCreateAsync(principal, request.OrgUnitId, request.OwnerGroupId, layer, cancellationToken))
            return new(InventoryResultCode.Forbidden, "You cannot create a node for this org unit and owner group.");
        if (!await db.ComponentOptions.AnyAsync(option => option.Group == "kind" && option.Behavior == request.NodeKind && option.IsActive, cancellationToken) ||
            !await db.ComponentOptions.AnyAsync(option => option.Group == "environment" && option.Behavior == request.Environment && option.IsActive, cancellationToken))
            return new(InventoryResultCode.Invalid, "Select an active kind and environment.");
        var metadataError = await ValidateMetadataAsync(request.ComponentMetadata, request.LifecycleStage, null, cancellationToken);
        if (metadataError is not null) return new(InventoryResultCode.Invalid, metadataError);
        if (await NameInUseAsync(name, null, cancellationToken))
            return new(InventoryResultCode.Conflict, "A component with this name already exists.");
        var node = await StageNodeAsync(principal, request, name, cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (IsNameConflict(exception))
        { return new(InventoryResultCode.Conflict, "A component with this name already exists."); }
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

    internal static ArchitectureLayer LayerFor(NodeKind kind) => kind switch
    {
        NodeKind.TechComponent => ArchitectureLayer.Technology,
        NodeKind.UserApplication or NodeKind.AutomatedProcess or NodeKind.ManualProcess => ArchitectureLayer.ApplicationProcess,
        NodeKind.BusinessService or NodeKind.BusinessCapability => ArchitectureLayer.Business,
        _ => throw new InvalidOperationException("Unexpected node kind.")
    };

    internal async Task<string?> ValidateMetadataAsync(
        ComponentMetadata? metadata, short lifecycle, Node? existing, CancellationToken cancellationToken)
    {
        if (metadata is null) return null;
        if ((existing is null || existing.ComponentTypeId is not null) && metadata.ComponentTypeId is null ||
            (existing is null || existing.ManagementId is not null) && metadata.ManagementId is null ||
            (existing is null || existing.LifecycleOptionId is not null) && metadata.LifecycleOptionId is null)
            return "Component type, ownership and management, and lifecycle stage are required.";
        if (metadata.EnvironmentName?.Length > 50 || metadata.EnvironmentName?.Any(char.IsControl) == true)
            return "Environment name must be at most 50 characters and contain no control characters.";
        var contact = NormalizeMetadataText(metadata.TechnicalContact);
        if (contact is not null && (contact.Length > 256 || !MailAddress.TryCreate(contact, out var address) ||
            !string.Equals(contact, address.Address, StringComparison.OrdinalIgnoreCase)))
            return "Enter a valid technical contact email address or team alias.";
        var selections = new (string Group, Guid? Value, Guid? Existing)[]
        {
            ("component_type", metadata.ComponentTypeId, existing?.ComponentTypeId),
            ("management", metadata.ManagementId, existing?.ManagementId),
            ("solution_type", metadata.SolutionTypeId, existing?.SolutionTypeId),
            ("lifecycle", metadata.LifecycleOptionId, existing?.LifecycleOptionId),
            ("fit", metadata.FitId, existing?.FitId)
        };
        var ids = selections.Where(selection => selection.Value is not null).Select(selection => selection.Value!.Value).ToArray();
        var options = await db.ComponentOptions.AsNoTracking().Where(option => ids.Contains(option.Id))
            .ToDictionaryAsync(option => option.Id, cancellationToken);
        foreach (var selection in selections)
        {
            if (selection.Value is not Guid selected) continue;
            if (!options.TryGetValue(selected, out var option) || option.Group != selection.Group ||
                (!option.IsActive && selection.Existing != selected))
                return $"Select a valid active {selection.Group.Replace('_', ' ')} value.";
            if (selection.Group == "lifecycle" && option.Behavior != lifecycle)
                return "The selected lifecycle value does not match the lifecycle behavior.";
        }
        return null;
    }

    private async Task<Guid?> FindLifecycleOptionAsync(short behavior, CancellationToken cancellationToken) =>
        await db.ComponentOptions.Where(option => option.Group == "lifecycle" && option.Behavior == behavior)
            .OrderByDescending(option => option.IsActive)
            .ThenByDescending(option => option.Id == DefaultActiveLifecycleOptionId)
            .ThenBy(option => option.SortOrder)
            .Select(option => (Guid?)option.Id).FirstOrDefaultAsync(cancellationToken);

    private static string? NormalizeMetadataText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool ValidComponentUrl(string? value)
    {
        value = NormalizeMetadataText(value);
        return value is null || value.Length <= 300 && Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps;
    }

    internal async Task<bool> NameInUseAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM nodes
            WHERE deleted_at IS NULL AND lower(btrim(name)) = lower(btrim({name}))
                AND (CAST({exceptId} AS uuid) IS NULL OR id <> {exceptId})
            """).AnyAsync(cancellationToken);

    internal static bool IsNameConflict(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_nodes_unique_active_name"
        };

    internal async Task<Node> StageNodeAsync(
        ClaimsPrincipal principal, CreateNodeRequest request, string name, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var node = new Node
        {
            Name = name,
            NodeKind = (NodeKind)request.NodeKind,
            ArchitectureLayer = LayerFor((NodeKind)request.NodeKind),
            OrgUnitId = request.OrgUnitId,
            Environment = (EnvironmentType)request.Environment,
            LifecycleStage = (LifecycleStage)request.LifecycleStage,
            CriticalityTier = (CriticalityTier)request.CriticalityTier,
            Description = NormalizeMetadataText(request.Description),
            ServiceUrl = NormalizeMetadataText(request.ServiceUrl),
            DocumentationUrl = NormalizeMetadataText(request.DocumentationUrl),
            CodeRepoUrl = NormalizeMetadataText(request.CodeRepoUrl),
            ComponentTypeId = request.ComponentMetadata?.ComponentTypeId,
            ManagementId = request.ComponentMetadata?.ManagementId,
            SolutionTypeId = request.ComponentMetadata?.SolutionTypeId,
            LifecycleOptionId = request.ComponentMetadata?.LifecycleOptionId ?? await FindLifecycleOptionAsync(request.LifecycleStage, cancellationToken),
            FitId = request.ComponentMetadata?.FitId,
            EnvironmentName = NormalizeMetadataText(request.ComponentMetadata?.EnvironmentName),
            TechnicalContact = NormalizeMetadataText(request.ComponentMetadata?.TechnicalContact),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Nodes.Add(node);
        if (request.OwnerGroupId is Guid ownerGroupId)
            db.NodeGroupPermissions.Add(new NodeGroupPermission { NodeId = node.Id, GroupId = ownerGroupId, AccessLevel = NodeAccessLevel.Owner });
        await audit.RecordNodeChangeAsync(principal, node, "node.create", cancellationToken);
        return node;
    }

    public virtual async Task<InventoryOptionsResponse?> GetOptionsAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var isAdmin = NodeAuthorizationService.IsInventoryManager(principal);
        var groups = await (from grp in db.Groups.AsNoTracking()
                            join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                            where isAdmin || (grp.CanCreateNodes && db.GroupMembers.Any(m => m.GroupId == grp.Id && m.UserId == userId.Value))
                            orderby org.Name, grp.Name
                            select new InventoryGroupOption(grp.Id, grp.Name, org.Id, org.Name))
            .ToListAsync(cancellationToken);
        var orgIds = groups.Select(group => group.OrgUnitId).Distinct().ToArray();
        var orgs = await db.OrgUnits.AsNoTracking().Where(org => isAdmin || orgIds.Contains(org.Id))
            .OrderBy(org => org.Name).Select(org => new InventoryOrgUnitOption(org.Id, org.Name)).ToListAsync(cancellationToken);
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
        if (node.Environment != (EnvironmentType)request.Environment.Value &&
            !await db.ComponentOptions.AnyAsync(option => option.Group == "environment" &&
                option.Behavior == request.Environment.Value && option.IsActive, cancellationToken))
            return new(InventoryResultCode.Invalid, "Select an active environment.");
        if ((request.ServiceUrl != node.ServiceUrl && !ValidComponentUrl(request.ServiceUrl)) ||
            (request.DocumentationUrl != node.DocumentationUrl && !ValidComponentUrl(request.DocumentationUrl)) ||
            (request.CodeRepoUrl != node.CodeRepoUrl && !ValidComponentUrl(request.CodeRepoUrl)))
            return new(InventoryResultCode.Invalid, "Links must be valid HTTPS URLs of at most 300 characters.");
        var metadataError = await ValidateMetadataAsync(request.ComponentMetadata, request.LifecycleStage.Value, node, cancellationToken);
        if (metadataError is not null) return new(InventoryResultCode.Invalid, metadataError);
        if (await NameInUseAsync(name, id, cancellationToken))
            return new(InventoryResultCode.Conflict, "A component with this name already exists.");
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
        var lifecycleChanged = node.LifecycleStage != (LifecycleStage)request.LifecycleStage.Value;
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
        if (request.ComponentMetadata is { } metadata)
        {
            node.ComponentTypeId = metadata.ComponentTypeId;
            node.ManagementId = metadata.ManagementId;
            node.SolutionTypeId = metadata.SolutionTypeId;
            node.LifecycleOptionId = metadata.LifecycleOptionId;
            node.FitId = metadata.FitId;
            node.EnvironmentName = NormalizeMetadataText(metadata.EnvironmentName);
            node.TechnicalContact = NormalizeMetadataText(metadata.TechnicalContact);
        }
        else if (lifecycleChanged)
        {
            node.LifecycleOptionId = await FindLifecycleOptionAsync(request.LifecycleStage.Value, cancellationToken);
        }
        node.UpdatedAt = DateTimeOffset.UtcNow;
        var existing = await (from owner in db.NodeOwners
                              join user in db.Users on owner.UserId equals user.Id
                              where owner.NodeId == id select owner).ToListAsync(cancellationToken);
        foreach (var owner in existing.Where(owner => !request.Owners.Contains(new OwnerAssignment(owner.UserId, (short)owner.OwnerType))))
            db.NodeOwners.Remove(owner);
        foreach (var owner in request.Owners.Where(owner => !existing.Any(item => item.UserId == owner.UserId && (short)item.OwnerType == owner.OwnerType)))
            db.NodeOwners.Add(new NodeOwner { NodeId = id, UserId = owner.UserId, OwnerType = (NodeOwnerType)owner.OwnerType });
        await audit.RecordNodeChangeAsync(principal, node, "node.edit", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving."); }
        catch (DbUpdateException exception) when (IsNameConflict(exception))
        { return new(InventoryResultCode.Conflict, "A component with this name already exists."); }
        if ((wasPublic || willBePublic) && publicDataChanged)
            await graph.QueuePublicStatusPublicationAsync("public-inventory-changed", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public async Task<InventoryResult> ApproveAsync(
        ClaimsPrincipal principal, Guid id, uint? version, CancellationToken cancellationToken)
    {
        if (version is null) return new(InventoryResultCode.Invalid, "A version is required.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!NodeAuthorizationService.IsInventoryManager(principal) ||
            await authorization.GetAccessAsync(principal, id, cancellationToken) is null)
            return new(InventoryResultCode.Forbidden, "Inventory manager access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        if (node.RowVersion != version || !node.NeedsApproval)
            return new(InventoryResultCode.Conflict, "Reload the node to review its current changes.");
        node.NeedsApproval = false;
        await audit.RecordAsync(principal, id, "node.approve", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public async Task<InventoryResult> DeleteAsync(
        ClaimsPrincipal principal, Guid id, uint? version, CancellationToken cancellationToken)
    {
        if (version is null) return new(InventoryResultCode.Invalid, "A version is required.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var actor = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actor is null || !NodeAuthorizationService.IsInventoryManager(principal))
            return new(InventoryResultCode.Forbidden, "Inventory manager access is required.");
        var node = await db.Nodes.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (node is null) return new(InventoryResultCode.NotFound);
        if (node.RowVersion != version)
            return new(InventoryResultCode.Conflict, "Reload the node before deleting it.");
        if (await graph.HasActiveDependenciesAsync(id, cancellationToken))
            return new(InventoryResultCode.Conflict, "Remove dependencies before deleting this node.");
        if (await db.AttestationReviews.AnyAsync(item => item.NodeId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, "This node has a governance record. Retire it instead.");
        if (await db.OutageComponents.AnyAsync(item => item.NodeId == id, cancellationToken) ||
            await db.OutageImpactSnapshots.AnyAsync(item => item.ImpactedNodeId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, "This node has outage history. Retire it instead.");
        var wasPublic = IsPublicProductionNode(node.VisibilityTier, node.Environment, node.LifecycleStage, node.PublicDisplayName);
        node.DeletedAt = DateTimeOffset.UtcNow;
        node.DeletedByUserId = actor;
        await audit.RecordAsync(principal, id, "node.delete", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (wasPublic) await graph.QueuePublicStatusPublicationAsync("public-inventory-changed", cancellationToken);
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
        node.LifecycleOptionId = await FindLifecycleOptionAsync((short)LifecycleStage.Retired, cancellationToken);
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordNodeChangeAsync(principal, node, "node.retire", cancellationToken);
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
        if (await NameInUseAsync(trimmed, id, cancellationToken))
            return new(InventoryResultCode.Conflict, "A component with this name already exists.");
        node.Name = trimmed;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordNodeChangeAsync(principal, node, "node.rename", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (IsNameConflict(exception))
        { return new(InventoryResultCode.Conflict, "A component with this name already exists."); }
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
        await audit.RecordNodeChangeAsync(principal, node, "node.visibility", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before changing visibility."); }
        if (wasPublic != willBePublic)
            await graph.QueuePublicStatusPublicationAsync("public-inventory-changed", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<(InventoryResultCode Code, IReadOnlyList<NodeGroupAccessOption>? Groups)> ListGroupAccessAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var access = await authorization.GetAccessAsync(principal, nodeId, cancellationToken);
        if (access is null) return (InventoryResultCode.NotFound, null);
        if (access < NodeAccessLevel.Owner) return (InventoryResultCode.Forbidden, null);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        var nodeOrgId = await db.Nodes.Where(node => node.Id == nodeId).Select(node => node.OrgUnitId)
            .SingleAsync(cancellationToken);
        var isAdmin = principal.IsInRole("SystemAdmin");
        var groups = await (from grp in db.Groups.AsNoTracking()
                            join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                            join permission in db.NodeGroupPermissions.AsNoTracking().Where(item => item.NodeId == nodeId)
                                on grp.Id equals permission.GroupId into permissions
                            from permission in permissions.DefaultIfEmpty()
                            where isAdmin || grp.OrgUnitId == nodeOrgId || permission != null ||
                                  db.GroupMembers.Any(member => member.GroupId == grp.Id && member.UserId == userId)
                            orderby org.Name, grp.Name
                            select new NodeGroupAccessOption(grp.Id, grp.Name, org.Id, org.Name,
                                permission == null ? null : (short?)permission.AccessLevel)).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (InventoryResultCode.Success, groups);
    }

    public virtual async Task<InventoryResult> SetGroupAccessAsync(
        ClaimsPrincipal principal, Guid nodeId, Guid groupId, short? accessLevel, CancellationToken cancellationToken,
        short? expectedAccessLevel = null, bool checkExpected = false)
    {
        if (accessLevel is not null && !Enum.IsDefined(typeof(NodeAccessLevel), accessLevel.Value))
            return new(InventoryResultCode.Invalid, "Select a valid access level.");
        if (checkExpected && expectedAccessLevel is not null && !Enum.IsDefined(typeof(NodeAccessLevel), expectedAccessLevel.Value))
            return new(InventoryResultCode.Invalid, $"Expected access level '{expectedAccessLevel}' is invalid.");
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
        if (checkExpected && (short?)grant?.AccessLevel != expectedAccessLevel)
            return new(InventoryResultCode.Conflict, $"Access for group ID '{groupId}' changed. Reload the component before saving.");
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
