using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Accord.Api.Core.Services;

public class InventoryGraphService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    public const int MapPageNodeLimit = 150;
    public const int MapPageEdgeLimit = 75;

    private IQueryable<HostingDefaultCandidate> HostingDefaultCandidates(Guid[]? selectedIds = null) =>
        from edge in db.DependencyEdges.AsNoTracking()
        join host in db.Nodes.AsNoTracking() on edge.SourceNodeId equals host.Id
        join hosted in db.Nodes.AsNoTracking() on edge.TargetNodeId equals hosted.Id
        join rule in db.HostingTypeRules.AsNoTracking()
            on new { Host = host.ComponentTypeId, Hosted = hosted.ComponentTypeId }
            equals new { Host = (Guid?)rule.HostTypeId, Hosted = (Guid?)rule.HostedTypeId }
        where (selectedIds == null || selectedIds.Contains(edge.Id)) &&
            edge.EndedAt == null && edge.RelationshipType == DependencyRelationshipType.DependsOn &&
            edge.Severity == DependencySeverity.Hard && edge.ApprovalStatus == DependencyApprovalStatus.Approved &&
            !db.DependencyEdges.Any(other => other.EndedAt == null &&
                other.SourceNodeId == edge.SourceNodeId && other.TargetNodeId == edge.TargetNodeId &&
                other.RelationshipType == DependencyRelationshipType.HostedOn)
        orderby host.Name, hosted.Name, edge.Id
        select new HostingDefaultCandidate(edge.Id, edge.RowVersion, host.Name, hosted.Name);

    public virtual async Task<IReadOnlyList<HostingDefaultCandidate>?> ListHostingDefaultCandidatesAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        return await HostingDefaultCandidates().ToListAsync(cancellationToken);
    }

    public virtual async Task<InventoryResult> ApplyHostingDefaultsAsync(
        ClaimsPrincipal principal, ApplyHostingDefaultsRequest request, CancellationToken cancellationToken)
    {
        if (request.Relationships is not { Count: > 0 } selections ||
            selections.Any(selection => selection is null || selection.Id == Guid.Empty) ||
            selections.Select(selection => selection.Id).Distinct().Count() != selections.Count)
            return new(InventoryResultCode.Invalid, "Select distinct relationships to convert.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var ids = selections.Select(selection => selection.Id).ToArray();
        var candidates = await HostingDefaultCandidates(ids).ToListAsync(cancellationToken);
        var versions = selections.ToDictionary(selection => selection.Id, selection => selection.RowVersion);
        if (candidates.Count != selections.Count || candidates.Any(candidate => versions[candidate.Id] != candidate.RowVersion))
            return new(InventoryResultCode.Conflict, "The selected relationships or hosting defaults changed. Review the list again.");
        var edges = await db.DependencyEdges.Where(edge => ids.Contains(edge.Id)).ToListAsync(cancellationToken);
        foreach (var edge in edges)
        {
            edge.RelationshipType = DependencyRelationshipType.HostedOn;
            await audit.RecordAsync(principal, edge.TargetNodeId, "dependency.hosting-default", cancellationToken, edge.Id);
        }
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        { return new(InventoryResultCode.Conflict, "The selected relationships changed. Review the list again."); }
        await RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<DependencyMapResponse?> GetMapAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var result = await GetMapCoreAsync(principal, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<DependencyMapResponse?> GetMapCoreAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;

        var visible = await authorization.VisibleNodes(principal, userId.Value)
            .OrderBy(node => node.Name).ThenBy(node => node.Id)
            .ToListAsync(cancellationToken);
        var included = visible.ToArray();
        var byId = included.ToDictionary(node => node.Id);
        var ids = byId.Keys.ToArray();
        var readableIds = included.Where(node => node.CanRead).Select(node => node.Id).ToArray();
        var statuses = await db.NodeStatuses.AsNoTracking().Where(status => status.IsEffective &&
                status.EffectiveTo == null && ids.Contains(status.NodeId))
            .ToDictionaryAsync(status => status.NodeId, status => status.Status, cancellationToken);
        var edges = await db.DependencyEdges.AsNoTracking()
            .Where(edge => edge.EndedAt == null && edge.ApprovalStatus == DependencyApprovalStatus.Approved &&
                ids.Contains(edge.SourceNodeId) && ids.Contains(edge.TargetNodeId) &&
                (readableIds.Contains(edge.SourceNodeId) || readableIds.Contains(edge.TargetNodeId)))
            .OrderBy(edge => edge.CreatedAt).ThenBy(edge => edge.Id)
            .ToListAsync(cancellationToken);
        var nodes = included.Select(node => new NodeReferenceResponse(node.Id, node.Name, node.NodeKind.ToString(),
            statuses.GetValueOrDefault(node.Id, HealthStatus.Healthy).ToString())).ToArray();
        var relationships = edges
            .Select(edge => ProjectMapEdge(edge, byId[edge.SourceNodeId], byId[edge.TargetNodeId])).ToArray();
        return new DependencyMapResponse(nodes, relationships, false);
    }

    internal sealed class StatusPageImpact
    {
        public Guid NodeId { get; set; }
        public short Planned { get; set; }
        public short Other { get; set; }
    }

    public virtual async Task<ComponentStatusResponse?> GetComponentStatusAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is not NodeAccessLevel access ||
            access < NodeAccessLevel.Read) return null;
        var map = await GetMapCoreAsync(principal, cancellationToken);
        if (map is null) return null;
        var byId = map.Nodes.ToDictionary(node => node.Id);
        if (!byId.ContainsKey(nodeId)) return null;
        var upstream = map.Edges.Where(edge => edge.ApprovalStatus == (short)DependencyApprovalStatus.Approved)
            .ToLookup(edge => edge.ConsumerNodeId, edge => edge.ProviderNodeId);
        var visited = new HashSet<Guid> { nodeId };
        var queue = new Queue<Guid>();
        queue.Enqueue(nodeId);
        while (queue.TryDequeue(out var current))
            foreach (var provider in upstream[current])
                if (visited.Add(provider)) queue.Enqueue(provider);

        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var readableIds = await authorization.VisibleNodes(principal, userId.Value).Where(node => node.CanRead)
            .Select(node => node.Id).ToArrayAsync(cancellationToken);
        var impactByNode = await GetStatusPageImpactsAsync(visited.ToArray(), readableIds, cancellationToken);
        var readable = readableIds.ToHashSet();
        NodeReferenceResponse Display(NodeReferenceResponse node) =>
            node with { EffectiveStatus = DisplayStatus(node.EffectiveStatus,
                readable.Contains(node.Id) ? impactByNode.GetValueOrDefault(node.Id) : null) };
        var statusNodeIds = visited.Where(readable.Contains).ToArray();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-365);
        var manualIntervals = await db.NodeStatuses.AsNoTracking().Where(status =>
                statusNodeIds.Contains(status.NodeId) && !status.IsEffective && status.SourceType == "Manual" &&
                status.Status != HealthStatus.Healthy && (status.EffectiveTo == null || status.EffectiveTo > cutoff))
            .Select(status => new RecordedStatusInterval(status.EffectiveFrom, status.EffectiveTo))
            .ToArrayAsync(cancellationToken);
        var result = new ComponentStatusResponse(Display(byId[nodeId]), visited.Where(id => id != nodeId && byId.ContainsKey(id))
            .Select(id => Display(byId[id])).OrderBy(node => node.Name).ThenBy(node => node.Id).ToArray(),
            statusNodeIds, manualIntervals);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    internal async Task<Dictionary<Guid, StatusPageImpact>> GetStatusPageImpactsAsync(
        Guid[] selectedIds, Guid[] readableIds, CancellationToken cancellationToken)
    {
        var plannedIds = await db.Outages.AsNoTracking().Where(outage =>
                outage.Type == OutageType.Planned && outage.ActivatedAt != null && outage.ResolvedAt == null &&
                db.OutageComponents.Any(component => component.OutageId == outage.Id) &&
                !db.OutageComponents.Any(component => component.OutageId == outage.Id && !readableIds.Contains(component.NodeId)))
            .Select(outage => outage.Id).ToArrayAsync(cancellationToken);
        // Keep propagation, including soft edges and corrections, aligned with RecomputeStatusesAsync.
        var impacts = await db.Database.SqlQuery<StatusPageImpact>($"""
            WITH RECURSIVE propagation(node_id, status, status_source, source_id, planned) AS (
                SELECT status.node_id, status.status, status.status_source, status.source_id,
                    status.status_source = 'Outage' AND status.source_id = ANY({plannedIds})
                FROM node_statuses status
                JOIN nodes source ON source.id = status.node_id AND source.deleted_at IS NULL
                WHERE NOT status.is_effective AND status.effective_to IS NULL AND status.status > 0
                UNION
                SELECT edge.target_node_id,
                    CASE WHEN edge.relationship_type = 2 THEN propagation.status
                         WHEN edge.edge_severity = 2 AND propagation.status = 2 THEN 1::smallint
                         ELSE propagation.status END,
                    propagation.status_source, propagation.source_id, propagation.planned
                FROM propagation
                JOIN dependency_edges edge ON edge.source_node_id = propagation.node_id
                JOIN nodes target ON target.id = edge.target_node_id AND target.deleted_at IS NULL
                WHERE edge.ended_at IS NULL AND edge.approval_status = 1
                    AND NOT (propagation.status_source = 'Outage' AND EXISTS (
                        SELECT 1 FROM outage_impact_snapshots correction
                        WHERE correction.outage_id = propagation.source_id
                            AND correction.impacted_node_id = edge.target_node_id
                            AND correction.is_not_actually_affected))
            )
            SELECT node_id AS "NodeId",
                COALESCE(MAX(status) FILTER (WHERE planned), 0)::smallint AS "Planned",
                COALESCE(MAX(status) FILTER (WHERE NOT planned), 0)::smallint AS "Other"
            FROM propagation WHERE node_id = ANY({selectedIds}) GROUP BY node_id
            """).ToListAsync(cancellationToken);
        return impacts.ToDictionary(item => item.NodeId);
    }

    internal static string? DisplayStatus(string? status, StatusPageImpact? impact) =>
        status is not ("Outage" or "Degraded") || impact is null ? status :
        impact.Other == (short)HealthStatus.Outage ? "Outage" :
        impact.Other == (short)HealthStatus.Degraded ? "Degraded" :
        impact.Planned > 0 ? "Planned" : status;

    public virtual async Task<IReadOnlyList<DependencyResponse>?> ListForNodeAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is not NodeAccessLevel access ||
            access < NodeAccessLevel.Read) return null;
        var edges = await (from edge in db.DependencyEdges.AsNoTracking()
                           join provider in db.Nodes.AsNoTracking() on edge.SourceNodeId equals provider.Id
                           join consumer in db.Nodes.AsNoTracking() on edge.TargetNodeId equals consumer.Id
                           where edge.EndedAt == null && (edge.SourceNodeId == nodeId || edge.TargetNodeId == nodeId)
                           orderby edge.CreatedAt, edge.Id
                           select new DependencyResponse(edge.Id, provider.Id, provider.Name, provider.NodeKind.ToString(),
                               consumer.Id, consumer.Name, consumer.NodeKind.ToString(), (short)edge.Severity,
                               (short)edge.ApprovalStatus, (short)edge.RelationshipType, (short)edge.RequestDirection,
                               edge.Notes, edge.NetworkProtocol, edge.NetworkPort, edge.RowVersion,
                               provider.LifecycleStage == LifecycleStage.Retired,
                               consumer.LifecycleStage == LifecycleStage.Retired, edge.EncryptionRequirement))
            .ToListAsync(cancellationToken);
        var visible = new List<DependencyResponse>(edges.Count);
        foreach (var edge in edges)
        {
            var providerAccess = edge.ProviderNodeId == nodeId ? access :
                await authorization.GetAccessAsync(principal, edge.ProviderNodeId, cancellationToken);
            var consumerAccess = edge.ConsumerNodeId == nodeId ? access :
                await authorization.GetAccessAsync(principal, edge.ConsumerNodeId, cancellationToken);
            if (providerAccess is null || consumerAccess is null) continue;
            var canReadDetails = providerAccess >= NodeAccessLevel.Read && consumerAccess >= NodeAccessLevel.Read;
            visible.Add(edge with
            {
                ProviderRetired = providerAccess >= NodeAccessLevel.Read ? edge.ProviderRetired : null,
                ConsumerRetired = consumerAccess >= NodeAccessLevel.Read ? edge.ConsumerRetired : null,
                RelationshipType = canReadDetails ? edge.RelationshipType : null,
                RequestDirection = canReadDetails ? edge.RequestDirection : null,
                Notes = canReadDetails ? edge.Notes : null,
                NetworkProtocol = canReadDetails ? edge.NetworkProtocol : null,
                NetworkPort = canReadDetails ? edge.NetworkPort : null,
                EncryptionRequirement = canReadDetails ? edge.EncryptionRequirement : null
            });
        }
        return visible;
    }

    public virtual async Task<DependencyMapPageResponse?> GetMapPageAsync(
        ClaimsPrincipal principal, bool relationships, Guid? after, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var visible = authorization.VisibleNodes(principal, userId.Value);
        VisibleInventoryNode[] included;
        DependencyResponse[] edges;
        Guid? next;
        if (relationships)
        {
            var query = from edge in db.DependencyEdges.AsNoTracking()
                        join provider in visible on edge.SourceNodeId equals provider.Id
                        join consumer in visible on edge.TargetNodeId equals consumer.Id
                        where edge.EndedAt == null && edge.ApprovalStatus == DependencyApprovalStatus.Approved &&
                            (provider.CanRead || consumer.CanRead)
                        select new { Edge = edge, Provider = provider, Consumer = consumer };
            if (after is Guid cursor) query = query.Where(item => item.Edge.Id.CompareTo(cursor) > 0);
            var rows = await query.OrderBy(item => item.Edge.Id).Take(MapPageEdgeLimit + 1).ToListAsync(cancellationToken);
            var page = rows.Take(MapPageEdgeLimit).ToArray();
            next = rows.Count > MapPageEdgeLimit ? page[^1].Edge.Id : null;
            included = page.SelectMany(item => new[] { item.Provider, item.Consumer }).DistinctBy(node => node.Id).ToArray();
            edges = page.Select(item => ProjectMapEdge(item.Edge, item.Provider, item.Consumer)).ToArray();
        }
        else
        {
            if (after is Guid cursor) visible = visible.Where(node => node.Id.CompareTo(cursor) > 0);
            var rows = await visible.OrderBy(node => node.Id).Take(MapPageNodeLimit + 1).ToListAsync(cancellationToken);
            included = rows.Take(MapPageNodeLimit).ToArray();
            next = rows.Count > MapPageNodeLimit ? included[^1].Id : null;
            edges = [];
        }
        var ids = included.Select(node => node.Id).ToArray();
        var statuses = await db.NodeStatuses.AsNoTracking().Where(status => status.IsEffective &&
                status.EffectiveTo == null && ids.Contains(status.NodeId))
            .ToDictionaryAsync(status => status.NodeId, status => status.Status, cancellationToken);
        var nodes = included.Select(node => new NodeReferenceResponse(node.Id, node.Name, node.NodeKind.ToString(),
            statuses.GetValueOrDefault(node.Id, HealthStatus.Healthy).ToString())).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return new(nodes, edges, next);
    }

    private static DependencyResponse ProjectMapEdge(
        DependencyEdge edge, VisibleInventoryNode provider, VisibleInventoryNode consumer)
    {
        var canReadDetails = provider.CanRead && consumer.CanRead;
        return new DependencyResponse(edge.Id, provider.Id, provider.Name, provider.NodeKind.ToString(),
            consumer.Id, consumer.Name, consumer.NodeKind.ToString(), (short)edge.Severity,
            (short)edge.ApprovalStatus, canReadDetails ? (short)edge.RelationshipType : null,
            canReadDetails ? (short)edge.RequestDirection : null, canReadDetails ? edge.Notes : null,
            canReadDetails ? edge.NetworkProtocol : null, canReadDetails ? edge.NetworkPort : null, edge.RowVersion,
            EncryptionRequirement: canReadDetails ? edge.EncryptionRequirement : null);
    }

    public virtual async Task<IReadOnlyList<NodeStatusHistoryEntry>?> GetStatusHistoryAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is not NodeAccessLevel access ||
            access < NodeAccessLevel.Read) return null;
        return await db.NodeStatuses.AsNoTracking().Where(status => status.NodeId == nodeId)
            .OrderByDescending(status => status.EffectiveFrom)
            .Select(status => new NodeStatusHistoryEntry(status.Status.ToString(), status.SourceType,
                status.IsEffective, status.EffectiveFrom, status.EffectiveTo))
            .ToListAsync(cancellationToken);
    }

    public virtual async Task<InventoryResult> CreateAsync(
        ClaimsPrincipal principal, Guid consumerId, CreateDependencyRequest request, CancellationToken cancellationToken)
    {
        if (!Valid(request)) return new(InventoryResultCode.Invalid, "Provide valid dependency attributes.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var result = await AddWithinTransactionAsync(principal, consumerId, request, cancellationToken);
        if (result.Code != InventoryResultCode.Success) return result;
        await db.SaveChangesAsync(cancellationToken);
        await RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    internal async Task<InventoryResult> CreateForNewNodeAsync(
        ClaimsPrincipal principal, Guid consumerId, CreateDependencyRequest request, CancellationToken cancellationToken)
    {
        if (!Valid(request)) return new(InventoryResultCode.Invalid, "Provide valid dependency attributes.");
        var result = await AddWithinTransactionAsync(principal, consumerId, request, cancellationToken);
        if (result.Code != InventoryResultCode.Success) return result;
        await db.SaveChangesAsync(cancellationToken);
        await RecomputeStatusesAsync(cancellationToken);
        return result;
    }

    internal async Task<InventoryResult> CreateForImportAsync(
        ClaimsPrincipal principal, Guid consumerId, CreateDependencyRequest request, CancellationToken cancellationToken)
    {
        if (!Valid(request)) return new(InventoryResultCode.Invalid, "Provide valid dependency attributes.");
        var result = await AddWithinTransactionAsync(principal, consumerId, request, cancellationToken, approved: true);
        if (result.Code == InventoryResultCode.Success) await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public virtual async Task<InventoryResult> UpdateAsync(
        ClaimsPrincipal principal, Guid consumerId, Guid edgeId, UpdateDependencyRequest request,
        CancellationToken cancellationToken)
    {
        if (!Valid(request))
            return new(InventoryResultCode.Invalid, "Provide valid dependency attributes and a version.");

        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var edge = await db.DependencyEdges.SingleOrDefaultAsync(item => item.Id == edgeId &&
            item.TargetNodeId == consumerId && item.EndedAt == null, cancellationToken);
        if (edge is null) return new(InventoryResultCode.NotFound);
        if (edge.RowVersion != request.RowVersion!.Value)
            return new(InventoryResultCode.Conflict, "This dependency changed. Reload it before saving.");

        var providerId = request.ProviderNodeId!.Value;
        var severity = request.Severity!.Value;
        var requestDirection = request.RequestDirection!.Value;
        var oldProviderAccess = await authorization.GetAccessAsync(principal, edge.SourceNodeId, cancellationToken);
        var newProviderAccess = await authorization.GetAccessAsync(principal, providerId, cancellationToken);
        var consumerAccess = await authorization.GetAccessAsync(principal, consumerId, cancellationToken);
        if (oldProviderAccess is null || newProviderAccess is null || consumerAccess is null)
            return new(InventoryResultCode.NotFound);
        if (oldProviderAccess < NodeAccessLevel.Reference || newProviderAccess < NodeAccessLevel.Reference ||
            consumerAccess < NodeAccessLevel.Write)
            return new(InventoryResultCode.Forbidden,
                "Reference access to both upstream providers and Write access to the downstream consumer are required.");
        if (request.EncryptionRequirement is not null &&
            (oldProviderAccess < NodeAccessLevel.Read || newProviderAccess < NodeAccessLevel.Read))
            return new(InventoryResultCode.Forbidden, "Read access to both providers is required to edit encryption requirements.");

        var nodes = await db.Nodes.Where(node =>
            node.Id == providerId || node.Id == consumerId).ToListAsync(cancellationToken);
        var provider = nodes.SingleOrDefault(node => node.Id == providerId);
        var consumer = nodes.SingleOrDefault(node => node.Id == consumerId);
        if (provider is null || consumer is null) return new(InventoryResultCode.NotFound);
        if (request.RelationshipType == (short)DependencyRelationshipType.HostedOn)
        {
            if (newProviderAccess < NodeAccessLevel.Read)
                return new(InventoryResultCode.Forbidden, "Read access to both endpoints is required for hosting.");
        }
        if (request.RelationshipType != (short)DependencyRelationshipType.HostedOn &&
            provider.ArchitectureLayer > consumer.ArchitectureLayer)
            return new(InventoryResultCode.Invalid, "An upstream provider cannot be in a higher architecture layer than its downstream consumer.");

        var closesCycle = await db.Database.SqlQuery<bool>($"""
            WITH RECURSIVE reachable(node_id) AS (
                SELECT {consumerId}::uuid
                UNION
                SELECT edge.target_node_id
                FROM dependency_edges edge
                JOIN reachable path ON edge.source_node_id = path.node_id
                WHERE edge.ended_at IS NULL AND edge.id <> {edgeId}
            )
            SELECT EXISTS (SELECT 1 FROM reachable WHERE node_id = {providerId}::uuid) AS "Value"
            """).SingleAsync(cancellationToken);
        if (closesCycle) return new(InventoryResultCode.Conflict, "This dependency would create a cycle.");
        var relationshipType = (DependencyRelationshipType)request.RelationshipType!.Value;
        if (await db.DependencyEdges.AnyAsync(item => item.Id != edgeId && item.EndedAt == null &&
            item.SourceNodeId == providerId && item.TargetNodeId == consumerId &&
            item.RelationshipType == relationshipType, cancellationToken))
            return new(InventoryResultCode.Conflict, "This dependency already exists.");

        var notes = NormalizeOptional(request.Notes);
        var networkProtocol = NormalizeOptional(request.NetworkProtocol);
        var encryption = request.EncryptionRequirement is null && edge.SourceNodeId == providerId
            ? edge.EncryptionRequirement : NormalizeOptional(request.EncryptionRequirement);
        var changed = edge.SourceNodeId != providerId ||
            edge.Severity != (DependencySeverity)severity ||
            edge.RelationshipType != relationshipType ||
            edge.RequestDirection != (DependencyRequestDirection)requestDirection ||
            edge.Notes != notes || edge.NetworkProtocol != networkProtocol || edge.NetworkPort != request.NetworkPort ||
            edge.EncryptionRequirement != encryption;
        if (!changed)
        {
            await transaction.CommitAsync(cancellationToken);
            return new(InventoryResultCode.Success);
        }

        edge.SourceNodeId = providerId;
        edge.Severity = (DependencySeverity)severity;
        edge.RelationshipType = relationshipType;
        edge.RequestDirection = (DependencyRequestDirection)requestDirection;
        edge.Notes = notes;
        edge.NetworkProtocol = networkProtocol;
        edge.NetworkPort = request.NetworkPort;
        edge.EncryptionRequirement = encryption;
        edge.ApprovalStatus = DependencyApprovalStatus.ProposedByDept;
        await audit.RecordAsync(principal, consumerId, "dependency.edit", cancellationToken, edge.Id);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(InventoryResultCode.Conflict, "This dependency changed. Reload it before saving.");
        }
        await RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    private async Task<InventoryResult> AddWithinTransactionAsync(
        ClaimsPrincipal principal, Guid consumerId, CreateDependencyRequest request, CancellationToken cancellationToken,
        bool approved = false)
    {
        var providerAccess = await authorization.GetAccessAsync(principal, request.ProviderNodeId, cancellationToken);
        var consumerAccess = await authorization.GetAccessAsync(principal, consumerId, cancellationToken);
        if (providerAccess is null || consumerAccess is null) return new(InventoryResultCode.NotFound);
        if (providerAccess < NodeAccessLevel.Reference || consumerAccess < NodeAccessLevel.Write)
            return new(InventoryResultCode.Forbidden, "Reference access to the upstream provider and Write access to the downstream consumer are required.");
        if (!string.IsNullOrWhiteSpace(request.EncryptionRequirement) && providerAccess < NodeAccessLevel.Read)
            return new(InventoryResultCode.Forbidden, "Read access to the provider is required to record encryption requirements.");
        var nodes = await db.Nodes.Where(node => node.Id == request.ProviderNodeId || node.Id == consumerId)
            .ToListAsync(cancellationToken);
        var provider = nodes.SingleOrDefault(node => node.Id == request.ProviderNodeId);
        var consumer = nodes.SingleOrDefault(node => node.Id == consumerId);
        if (provider is null || consumer is null) return new(InventoryResultCode.NotFound);
        if (request.RelationshipType == (short)DependencyRelationshipType.HostedOn)
        {
            if (providerAccess < NodeAccessLevel.Read)
                return new(InventoryResultCode.Forbidden, "Read access to both endpoints is required for hosting.");
        }
        if (request.RelationshipType != (short)DependencyRelationshipType.HostedOn &&
            provider.ArchitectureLayer > consumer.ArchitectureLayer)
            return new(InventoryResultCode.Invalid, "An upstream provider cannot be in a higher architecture layer than its downstream consumer.");
        var closesCycle = await db.Database.SqlQuery<bool>($"""
            WITH RECURSIVE reachable(node_id) AS (
                SELECT {consumerId}::uuid
                UNION
                SELECT edge.target_node_id
                FROM dependency_edges edge
                JOIN reachable path ON edge.source_node_id = path.node_id
                WHERE edge.ended_at IS NULL
            )
            SELECT EXISTS (SELECT 1 FROM reachable WHERE node_id = {request.ProviderNodeId}::uuid) AS "Value"
            """).SingleAsync(cancellationToken);
        if (closesCycle) return new(InventoryResultCode.Conflict, "This dependency would create a cycle.");
        if (await db.DependencyEdges.AnyAsync(edge => edge.EndedAt == null && edge.SourceNodeId == request.ProviderNodeId &&
            edge.TargetNodeId == consumerId && edge.RelationshipType == (DependencyRelationshipType)request.RelationshipType,
            cancellationToken))
            return new(InventoryResultCode.Conflict, "This dependency already exists.");
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        var edge = new DependencyEdge
        {
            SourceNodeId = provider.Id,
            TargetNodeId = consumer.Id,
            Severity = (DependencySeverity)request.Severity,
            ApprovalStatus = approved ? DependencyApprovalStatus.Approved : DependencyApprovalStatus.ProposedByDept,
            RelationshipType = (DependencyRelationshipType)request.RelationshipType,
            RequestDirection = (DependencyRequestDirection)request.RequestDirection,
            Notes = NormalizeOptional(request.Notes),
            NetworkProtocol = NormalizeOptional(request.NetworkProtocol),
            NetworkPort = request.NetworkPort,
            EncryptionRequirement = NormalizeOptional(request.EncryptionRequirement),
            CreatedByUserId = actorId.Value,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.DependencyEdges.Add(edge);
        await audit.RecordAsync(principal, consumerId, "dependency.create", cancellationToken, edge.Id);
        if (approved) await audit.RecordAsync(principal, consumerId, "dependency.approval", cancellationToken, edge.Id);
        return new(InventoryResultCode.Success, Id: edge.Id);
    }

    public virtual async Task<InventoryResult> SetApprovalAsync(
        ClaimsPrincipal principal, Guid consumerId, Guid edgeId, short approvalStatus, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(DependencyApprovalStatus), approvalStatus))
            return new(InventoryResultCode.Invalid, "Select a valid approval status.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await IsApproverAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Governance administrator access is required.");
        var edge = await db.DependencyEdges.SingleOrDefaultAsync(item => item.Id == edgeId &&
            item.TargetNodeId == consumerId && item.EndedAt == null, cancellationToken);
        if (edge is null) return new(InventoryResultCode.NotFound);
        var providerAccess = await authorization.GetAccessAsync(principal, edge.SourceNodeId, cancellationToken);
        var consumerAccess = await authorization.GetAccessAsync(principal, edge.TargetNodeId, cancellationToken);
        if (providerAccess is null || consumerAccess is null) return new(InventoryResultCode.NotFound);
        if (providerAccess < NodeAccessLevel.Reference || consumerAccess < NodeAccessLevel.Read)
            return new(InventoryResultCode.Forbidden);
        edge.ApprovalStatus = (DependencyApprovalStatus)approvalStatus;
        await audit.RecordAsync(principal, consumerId, "dependency.approval", cancellationToken, edgeId);
        await db.SaveChangesAsync(cancellationToken);
        await RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> RemoveAsync(
        ClaimsPrincipal principal, Guid consumerId, Guid edgeId, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var edge = await db.DependencyEdges.SingleOrDefaultAsync(item => item.Id == edgeId &&
            item.TargetNodeId == consumerId && item.EndedAt == null, cancellationToken);
        if (edge is null) return new(InventoryResultCode.NotFound);
        var providerAccess = await authorization.GetAccessAsync(principal, edge.SourceNodeId, cancellationToken);
        var consumerAccess = await authorization.GetAccessAsync(principal, edge.TargetNodeId, cancellationToken);
        if (providerAccess is null || consumerAccess is null) return new(InventoryResultCode.NotFound);
        if (providerAccess < NodeAccessLevel.Reference || consumerAccess < NodeAccessLevel.Write)
            return new(InventoryResultCode.Forbidden);
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        edge.EndedAt = DateTimeOffset.UtcNow;
        edge.EndedByUserId = actorId.Value;
        await audit.RecordAsync(principal, consumerId, "dependency.remove", cancellationToken, edgeId);
        await db.SaveChangesAsync(cancellationToken);
        await RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> SetStatusSourceAsync(
        ClaimsPrincipal principal, Guid nodeId, string sourceType, Guid sourceId, short? status,
        CancellationToken cancellationToken)
    {
        if (!ValidStatusSource(sourceType, sourceId, status))
            return new(InventoryResultCode.Invalid, "Provide a valid status source and value.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, nodeId, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden);
        if (await db.Nodes.AnyAsync(node => node.Id == nodeId && node.LifecycleStage == LifecycleStage.Retired, cancellationToken))
            return new(InventoryResultCode.Conflict, "Retired nodes cannot have status changes.");
        var changedAt = DateTimeOffset.UtcNow;
        var sourceHistory = db.NodeStatuses.Where(item => item.NodeId == nodeId &&
            !item.IsEffective && item.SourceId == sourceId && item.SourceType == sourceType);
        var active = await sourceHistory.SingleOrDefaultAsync(item => item.EffectiveTo == null, cancellationToken);
        if (active is not null)
        {
            active.EffectiveTo = changedAt;
            await db.SaveChangesAsync(cancellationToken);
        }
        if (status is short value)
        {
            db.NodeStatuses.Add(new NodeStatus
            {
                NodeId = nodeId,
                Status = (HealthStatus)value,
                SourceType = sourceType,
                SourceId = sourceId,
                EffectiveFrom = changedAt
            });
        }
        await audit.RecordAsync(principal, nodeId, status is null ? "node.status.clear" : "node.status.set",
            cancellationToken, sourceId == Guid.Empty ? null : sourceId);
        await db.SaveChangesAsync(cancellationToken);
        await RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    internal async Task RecomputeStatusesAsync(CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            WITH RECURSIVE propagation(node_id, status, status_source, source_id) AS (
                SELECT status.node_id, status.status, status.status_source, status.source_id
                FROM node_statuses status
                JOIN nodes source ON source.id = status.node_id AND source.deleted_at IS NULL
                WHERE NOT status.is_effective AND status.effective_to IS NULL AND status.status > 0
                UNION
                SELECT edge.target_node_id,
                    CASE
                        WHEN edge.relationship_type = 2 THEN propagation.status
                        WHEN edge.edge_severity = 2 AND propagation.status = 2 THEN 1::smallint
                        ELSE propagation.status
                    END,
                    propagation.status_source,
                    propagation.source_id
                FROM propagation
                JOIN dependency_edges edge ON edge.source_node_id = propagation.node_id
                JOIN nodes target ON target.id = edge.target_node_id AND target.deleted_at IS NULL
                WHERE edge.ended_at IS NULL AND edge.approval_status = 1
                    AND NOT (propagation.status_source = 'Outage' AND EXISTS (
                        SELECT 1 FROM outage_impact_snapshots correction
                        WHERE correction.outage_id = propagation.source_id
                            AND correction.impacted_node_id = edge.target_node_id
                            AND correction.is_not_actually_affected
                    ))
            )
            SELECT node.id, COALESCE(MAX(propagation.status), 0)::smallint
            FROM nodes node
            LEFT JOIN propagation ON propagation.node_id = node.id
            WHERE node.deleted_at IS NULL
            GROUP BY node.id
            """;
        var connection = command.Connection!;
        var closeConnection = connection.State != ConnectionState.Open;
        if (closeConnection) await connection.OpenAsync(cancellationToken);
        var computed = new Dictionary<Guid, HealthStatus>();
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                computed.Add(reader.GetGuid(0), (HealthStatus)reader.GetInt16(1));
        }
        finally
        {
            if (closeConnection) await connection.CloseAsync();
        }

        var current = await db.NodeStatuses.Where(status => status.IsEffective && status.EffectiveTo == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var replacements = new List<(Guid NodeId, HealthStatus Status)>();
        var endedExisting = false;
        foreach (var (nodeId, value) in computed)
        {
            var existing = current.SingleOrDefault(status => status.NodeId == nodeId);
            if (existing?.Status == value) continue;
            if (existing is not null)
            {
                existing.EffectiveTo = now;
                endedExisting = true;
            }
            replacements.Add((nodeId, value));
        }
        if (endedExisting) await db.SaveChangesAsync(cancellationToken);
        foreach (var (nodeId, value) in replacements)
        {
            db.NodeStatuses.Add(new NodeStatus
            {
                NodeId = nodeId,
                Status = value,
                SourceType = "Effective",
                SourceId = Guid.Empty,
                IsEffective = true,
                EffectiveFrom = now
            });
        }
        var changedNodeIds = replacements.Select(replacement => replacement.NodeId).ToArray();
        if (changedNodeIds.Length > 0 && await db.Nodes.AnyAsync(node =>
                changedNodeIds.Contains(node.Id) &&
                node.VisibilityTier == VisibilityTier.Public &&
                node.Environment == EnvironmentType.Prod &&
                node.LifecycleStage == LifecycleStage.Active &&
                node.PublicDisplayName != null && node.PublicDisplayName != "",
                cancellationToken))
        {
            await QueuePublicStatusPublicationAsync("effective-status-changed", cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    internal Task<int> QueuePublicStatusPublicationAsync(string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dispatch_control_records
                (id, event_type, aggregate_id, payload, deduplication_key, created_at)
            VALUES
                ({Guid.CreateVersion7()}, {"public-status.publish"}, {Guid.Empty},
                 {JsonSerializer.Serialize(new { reason })}::jsonb, {"public-status"}, {DateTimeOffset.UtcNow})
            ON CONFLICT (deduplication_key)
                WHERE processing_status = 0 AND deduplication_key IS NOT NULL
            DO UPDATE SET
                aggregate_id = EXCLUDED.aggregate_id,
                payload = EXCLUDED.payload,
                created_at = EXCLUDED.created_at
            """, cancellationToken);

    internal async Task<HealthStatus> GetEffectiveStatusAsync(Guid nodeId, CancellationToken cancellationToken) =>
        await db.NodeStatuses.AsNoTracking().Where(status => status.NodeId == nodeId &&
            status.IsEffective && status.EffectiveTo == null).Select(status => (HealthStatus?)status.Status)
            .SingleOrDefaultAsync(cancellationToken) ?? HealthStatus.Healthy;

    internal async Task<HealthStatus> GetDirectStatusAsync(Guid nodeId, CancellationToken cancellationToken) =>
        await db.NodeStatuses.AsNoTracking().Where(status => status.NodeId == nodeId &&
            !status.IsEffective && status.EffectiveTo == null).Select(status => (HealthStatus?)status.Status)
            .MaxAsync(cancellationToken) ?? HealthStatus.Healthy;

    internal async Task<bool> HasActiveDependenciesAsync(Guid nodeId, CancellationToken cancellationToken) =>
        await db.DependencyEdges.AnyAsync(edge => edge.EndedAt == null &&
            (edge.SourceNodeId == nodeId || edge.TargetNodeId == nodeId), cancellationToken);

    private async Task<bool> IsApproverAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) =>
        await authorization.ResolveUserIdAsync(principal, cancellationToken) is not null &&
        (NodeAuthorizationService.IsInventoryManager(principal) || principal.IsInRole("GovernanceAdmin"));

    private static bool Valid(CreateDependencyRequest request) =>
        ValidDependencyAttributes(request.ProviderNodeId, request.Severity, request.RelationshipType,
            request.RequestDirection, request.Notes, request.NetworkProtocol, request.NetworkPort, request.EncryptionRequirement);

    private static bool Valid(UpdateDependencyRequest request) =>
        request.RowVersion is not null && request.ProviderNodeId is Guid providerId &&
        request.Severity is short severity && request.RelationshipType is short relationshipType &&
        request.RequestDirection is short requestDirection &&
        ValidDependencyAttributes(providerId, severity, relationshipType, requestDirection,
            request.Notes, request.NetworkProtocol, request.NetworkPort, request.EncryptionRequirement);

    private static bool ValidDependencyAttributes(
        Guid providerId, short severity, short relationshipType, short requestDirection,
        string? notes, string? networkProtocol, int? networkPort, string? encryptionRequirement) =>
        providerId != Guid.Empty &&
        Enum.IsDefined(typeof(DependencySeverity), severity) &&
        Enum.IsDefined(typeof(DependencyRelationshipType), relationshipType) &&
        Enum.IsDefined(typeof(DependencyRequestDirection), requestDirection) &&
        (notes is null || notes.Length <= 4000) &&
        (networkProtocol is null || networkProtocol.Length <= 30) &&
        (encryptionRequirement is null || encryptionRequirement.Length <= 80 && !encryptionRequirement.Any(char.IsControl)) &&
        networkPort is null or >= 1 and <= 65535;

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool ValidStatusSource(string sourceType, Guid sourceId, short? status) =>
        sourceType is "Manual" or "Outage" or "Maintenance" &&
        (sourceType == "Manual" ? sourceId == Guid.Empty : sourceId != Guid.Empty) &&
        (status is null || Enum.IsDefined(typeof(HealthStatus), status.Value));
}
