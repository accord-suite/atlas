using System.Security.Claims;
using System.Text.Json;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class InventoryIncidentService(
    InventoryDbContext db,
    NodeAuthorizationService authorization,
    InventoryGraphService graph,
    InventoryMutationLock mutationLock,
    InventoryAuditService audit)
{
    public virtual async Task<IReadOnlyList<OutageResponse>?> ListAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (await authorization.ResolveUserIdAsync(principal, cancellationToken) is null) return null;
        var ids = await db.Outages.AsNoTracking().OrderByDescending(outage => outage.StartsAt)
            .Select(outage => outage.Id).ToListAsync(cancellationToken);
        var result = new List<OutageResponse>();
        foreach (var id in ids)
        {
            var outage = await GetAsync(principal, id, cancellationToken);
            if (outage is not null) result.Add(outage);
        }
        return result;
    }

    public virtual async Task<OutageResponse?> GetAsync(
        ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        var outage = await db.Outages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (outage is null) return null;
        var componentIds = await db.OutageComponents.AsNoTracking().Where(component => component.OutageId == id)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        if (componentIds.Count == 0) return null;
        foreach (var nodeId in componentIds)
        {
            if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Read)
                return null;
        }

        var impactRows = await db.OutageImpactSnapshots.AsNoTracking().Where(snapshot =>
                snapshot.OutageId == id && !snapshot.IsNotActuallyAffected)
            .Select(snapshot => new { snapshot.ImpactedNodeId, snapshot.RootNodeId, snapshot.Status })
            .ToListAsync(cancellationToken);
        var impacts = impactRows.GroupBy(row => row.ImpactedNodeId)
            .ToDictionary(group => group.Key, group => new
            {
                Status = group.Max(row => (short)row.Status),
                RootIds = group.Select(row => row.RootNodeId).Distinct().ToArray()
            });
        var impactedNodeIds = impacts.Keys.ToArray();
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        var impactedNodes = await db.Nodes.AsNoTracking().Where(node => impactedNodeIds.Contains(node.Id))
            .Select(node => new { node.Id, node.Name, node.NodeKind,
                IsOwner = db.NodeOwners.Any(owner => owner.NodeId == node.Id && owner.UserId == userId) })
            .OrderBy(node => node.Name).ThenBy(node => node.Id)
            .ToListAsync(cancellationToken);
        var visible = new List<OutageNodeResponse>(impactedNodes.Count);
        foreach (var node in impactedNodes)
        {
            if (await authorization.GetAccessAsync(principal, node.Id, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Reference)
                continue;
            visible.Add(new(node.Id, node.Name, node.NodeKind.ToString(), ((HealthStatus)impacts[node.Id].Status).ToString(),
                componentIds.Contains(node.Id), access >= NodeAccessLevel.Read ? impacts[node.Id].RootIds : null,
                principal.IsInRole("IncidentAdmin") || access >= NodeAccessLevel.Write || node.IsOwner));
        }

        var updates = await (from update in db.OutageUpdates.AsNoTracking()
                             join user in db.Users.AsNoTracking() on update.CreatedByUserId equals user.Id
                             where update.OutageId == id
                             orderby update.CreatedAt, update.Id
                             select new OutageUpdateResponse(update.Id, update.Message, update.CreatedAt, user.DisplayName))
            .ToListAsync(cancellationToken);
        var status = outage.ResolvedAt is not null
            ? "Resolved"
            : outage.ActivatedAt is null ? "Scheduled" : "Active";
        return new(outage.Id, outage.Title, outage.Description, outage.Type.ToString(), outage.Severity.ToString(),
            outage.Frequency.ToString(), status, outage.StartsAt, outage.EndsAt, outage.CreatedAt, outage.ResolvedAt,
            outage.RowVersion, visible, updates, outage.ActivatedAt);
    }

    public virtual async Task<InventoryResult> CreateAsync(
        ClaimsPrincipal principal, CreateOutageRequest request, CancellationToken cancellationToken)
    {
        if (!Valid(request)) return new(InventoryResultCode.Invalid, "Provide a title, valid outage details, and affected nodes.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await CanManageAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Incident administrator access is required.");
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        var nodes = await db.Nodes.Where(node => request.AffectedNodeIds!.Contains(node.Id)).ToListAsync(cancellationToken);
        if (nodes.Count != request.AffectedNodeIds!.Distinct().Count() ||
            nodes.Any(node => node.LifecycleStage == LifecycleStage.Retired))
            return new(InventoryResultCode.Invalid, "Select active inventory records.");
        foreach (var node in nodes)
        {
            if (await authorization.GetAccessAsync(principal, node.Id, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Read)
                return new(InventoryResultCode.Forbidden, "Read access to every affected inventory record is required.");
        }

        var now = DateTimeOffset.UtcNow;
        var historical = request.EndsAt is DateTimeOffset end && end <= now;
        var outage = new Outage
        {
            Title = request.Title!.Trim(),
            Description = NormalizeOptional(request.Description),
            Type = (OutageType)request.Type,
            Severity = (IncidentSeverity)request.Severity,
            Frequency = (IncidentFrequency)request.Frequency,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            ActivatedAt = historical ? request.StartsAt : request.StartsAt <= now ? now : null,
            ResolvedAt = historical ? request.EndsAt : null,
            ResolvedByUserId = historical ? actorId : null,
            CreatedByUserId = actorId!.Value,
            CreatedAt = now
        };
        db.Outages.Add(outage);
        foreach (var node in nodes)
            db.OutageComponents.Add(new OutageComponent { OutageId = outage.Id, NodeId = node.Id });
        await db.SaveChangesAsync(cancellationToken);
        if (!historical && outage.StartsAt <= now)
            await SetOutageSourcesAsync(outage, nodes.Select(node => node.Id), cancellationToken);
        await CaptureImpactSnapshotAsync(outage, cancellationToken);
        await graph.RecomputeStatusesAsync(cancellationToken);
        await audit.RecordAsync(principal, outage.Id, "outage.create", cancellationToken);
        AddControlRecord("outage.created", outage.Id, new
        {
            affectedNodeIds = nodes.Select(node => node.Id).ToArray(),
            outage.StartsAt,
            outage.Type
        });
        if (historical)
        {
            await audit.RecordAsync(principal, outage.Id, "outage.resolve", cancellationToken);
            AddControlRecord("outage.resolved", outage.Id, new { outage.ResolvedAt });
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: outage.Id);
    }

    public virtual async Task<InventoryResult> UpdateAsync(
        ClaimsPrincipal principal, Guid id, UpdateOutageRequest request, CancellationToken cancellationToken)
    {
        if (!Valid(request)) return new(InventoryResultCode.Invalid, "Provide valid outage details and a version.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await CanManageAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Incident administrator access is required.");
        var outage = await db.Outages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (outage is null) return new(InventoryResultCode.NotFound);
        if (outage.ResolvedAt is not null) return new(InventoryResultCode.Conflict, "Resolved outages cannot be edited.");
        if (outage.RowVersion != request.RowVersion)
            return new(InventoryResultCode.Conflict, "This outage changed. Reload it before saving.");
        var nodes = await db.OutageComponents.Where(component => component.OutageId == id)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        foreach (var nodeId in nodes)
        {
            if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Read)
                return new(InventoryResultCode.NotFound);
        }

        outage.Title = request.Title!.Trim();
        outage.Description = NormalizeOptional(request.Description);
        outage.Severity = (IncidentSeverity)request.Severity!.Value;
        outage.Frequency = (IncidentFrequency)request.Frequency!.Value;
        outage.EndsAt = request.EndsAt;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(InventoryResultCode.Conflict, "This outage changed. Reload it before saving.");
        }
        if (outage.StartsAt <= DateTimeOffset.UtcNow)
            await SetOutageSourcesAsync(outage, nodes, cancellationToken);
        await CaptureImpactSnapshotAsync(outage, cancellationToken);
        await graph.RecomputeStatusesAsync(cancellationToken);
        await audit.RecordAsync(principal, outage.Id, "outage.update", cancellationToken);
        AddControlRecord("outage.updated", outage.Id, new { outage.Severity, outage.Frequency, outage.EndsAt });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> ActivateAsync(
        ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await CanManageAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Incident administrator access is required.");
        var outage = await db.Outages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (outage is null) return new(InventoryResultCode.NotFound);
        if (outage.ResolvedAt is not null) return new(InventoryResultCode.Conflict, "Resolved outages cannot be activated.");
        if (outage.StartsAt > DateTimeOffset.UtcNow)
            return new(InventoryResultCode.Conflict, "A planned outage cannot be activated before its scheduled start.");
        if (outage.EndsAt is DateTimeOffset endsAt && endsAt <= DateTimeOffset.UtcNow)
            return new(InventoryResultCode.Conflict, "An outage cannot be activated after its scheduled end.");
        if (outage.ActivatedAt is not null) return new(InventoryResultCode.Success);
        var nodes = await db.OutageComponents.Where(component => component.OutageId == id)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        if (!await CanReadAllComponentsAsync(principal, id, cancellationToken)) return new(InventoryResultCode.NotFound);
        outage.ActivatedAt = DateTimeOffset.UtcNow;
        await SetOutageSourcesAsync(outage, nodes, cancellationToken);
        await graph.RecomputeStatusesAsync(cancellationToken);
        await audit.RecordAsync(principal, id, "outage.activate", cancellationToken);
        AddControlRecord("outage.started", id, new { outage.StartsAt });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<int> ProcessScheduledOutagesAsync(
        Guid workerActorUserId, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await db.Users.AnyAsync(user => user.Id == workerActorUserId, cancellationToken))
            throw new InvalidOperationException("The configured worker audit actor is not an active inventory user.");

        var now = DateTimeOffset.UtcNow;
        var ending = await db.Outages.Where(outage =>
                outage.ResolvedAt == null && outage.EndsAt != null && outage.EndsAt <= now)
            .OrderBy(outage => outage.EndsAt).ThenBy(outage => outage.Id)
            .ToListAsync(cancellationToken);
        var starting = await db.Outages.Where(outage =>
                outage.ResolvedAt == null && outage.ActivatedAt == null && outage.StartsAt <= now &&
                (outage.EndsAt == null || outage.EndsAt > now))
            .OrderBy(outage => outage.StartsAt).ThenBy(outage => outage.Id)
            .ToListAsync(cancellationToken);

        foreach (var outage in ending)
        {
            outage.ResolvedAt = now;
            await EndOutageSourcesAsync(outage.Id, now, cancellationToken);
            await audit.RecordSystemAsync(workerActorUserId, outage.Id, "outage.auto-resolve",
                cancellationToken);
            AddControlRecord("outage.resolved", outage.Id, new { outage.ResolvedAt, automatic = true });
        }

        foreach (var outage in starting)
        {
            var nodeIds = await db.OutageComponents.Where(component => component.OutageId == outage.Id)
                .Select(component => component.NodeId).ToListAsync(cancellationToken);
            outage.ActivatedAt = now;
            await SetOutageSourcesAsync(outage, nodeIds, cancellationToken);
            await CaptureImpactSnapshotAsync(outage, cancellationToken);
            await audit.RecordSystemAsync(workerActorUserId, outage.Id, "outage.auto-start",
                cancellationToken);
            AddControlRecord("outage.started", outage.Id, new { outage.ActivatedAt, automatic = true });
        }

        if (ending.Count > 0 || starting.Count > 0)
        {
            await graph.RecomputeStatusesAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return ending.Count + starting.Count;
    }

    public virtual async Task<InventoryResult> AddUpdateAsync(
        ClaimsPrincipal principal, Guid id, string? message, CancellationToken cancellationToken)
    {
        var normalized = NormalizeOptional(message);
        if (normalized is null || normalized.Length > 2000)
            return new(InventoryResultCode.Invalid, "An update of at most 2000 characters is required.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await CanManageAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Incident administrator access is required.");
        var outage = await db.Outages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (outage is null) return new(InventoryResultCode.NotFound);
        if (outage.ResolvedAt is not null) return new(InventoryResultCode.Conflict, "Resolved outages cannot be updated.");
        if (!await CanReadAllComponentsAsync(principal, id, cancellationToken)) return new(InventoryResultCode.NotFound);
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        var update = new OutageUpdate
        {
            OutageId = id,
            Message = normalized,
            CreatedByUserId = actorId!.Value,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.OutageUpdates.Add(update);
        AddControlRecord("outage.updated", id, new { update.Id });
        await audit.RecordAsync(principal, id, "outage.update-note", cancellationToken, update.Id);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: update.Id);
    }

    public virtual async Task<InventoryResult> ResolveAsync(
        ClaimsPrincipal principal, Guid id, uint? rowVersion, CancellationToken cancellationToken)
    {
        if (rowVersion is null) return new(InventoryResultCode.Invalid, "An outage version is required.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await CanManageAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Incident administrator access is required.");
        var outage = await db.Outages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (outage is null) return new(InventoryResultCode.NotFound);
        if (outage.ResolvedAt is not null) return new(InventoryResultCode.Conflict, "The outage is already resolved.");
        if (outage.RowVersion != rowVersion) return new(InventoryResultCode.Conflict, "This outage changed. Reload it before saving.");
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        if (!await CanReadAllComponentsAsync(principal, id, cancellationToken)) return new(InventoryResultCode.NotFound);
        var now = DateTimeOffset.UtcNow;
        outage.ResolvedAt = now;
        outage.ResolvedByUserId = actorId;
        await EndOutageSourcesAsync(id, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await graph.RecomputeStatusesAsync(cancellationToken);
        await audit.RecordAsync(principal, id, "outage.resolve", cancellationToken);
        AddControlRecord("outage.resolved", id, new { outage.ResolvedAt });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> MarkNotActuallyAffectedAsync(
        ClaimsPrincipal principal, Guid outageId, Guid nodeId, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var outage = await db.Outages.SingleOrDefaultAsync(item => item.Id == outageId, cancellationToken);
        if (outage is null) return new(InventoryResultCode.NotFound);
        var isIncidentAdmin = await CanManageAsync(principal, cancellationToken);
        if (!isIncidentAdmin && !await CanVerifyNodeAsync(principal, nodeId, cancellationToken))
            return new(InventoryResultCode.NotFound);
        var snapshots = await db.OutageImpactSnapshots.Where(snapshot =>
            snapshot.OutageId == outageId && snapshot.ImpactedNodeId == nodeId).ToListAsync(cancellationToken);
        if (snapshots.Count == 0) return new(InventoryResultCode.NotFound);
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        var now = DateTimeOffset.UtcNow;
        foreach (var snapshot in snapshots)
        {
            snapshot.IsNotActuallyAffected = true;
            snapshot.CorrectedAt = now;
            snapshot.CorrectedByUserId = actorId;
        }
        var directSource = await db.NodeStatuses.SingleOrDefaultAsync(status =>
            status.NodeId == nodeId && !status.IsEffective && status.SourceType == "Outage" &&
            status.SourceId == outageId && status.EffectiveTo == null, cancellationToken);
        if (directSource is not null) directSource.EffectiveTo = now;
        await db.SaveChangesAsync(cancellationToken);
        await graph.RecomputeStatusesAsync(cancellationToken);
        await audit.RecordAsync(principal, outageId, "outage.not-actually-affected", cancellationToken, nodeId);
        AddControlRecord("outage.impact-corrected", outageId, new { nodeId });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> CreateHealthChecksAsync(
        ClaimsPrincipal principal, Guid outageId, CreateOutageHealthChecksRequest request,
        CancellationToken cancellationToken)
    {
        if (request.NodeIds is null || request.NodeIds.Count == 0 ||
            request.NodeIds.Count > 200 || request.NodeIds.Distinct().Count() != request.NodeIds.Count)
            return new(InventoryResultCode.Invalid, "Select one or more valid affected records.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await CanManageAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "Incident administrator access is required.");
        var outage = await db.Outages.SingleOrDefaultAsync(item => item.Id == outageId, cancellationToken);
        if (outage is null) return new(InventoryResultCode.NotFound);
        if (outage.ResolvedAt is not null)
            return new(InventoryResultCode.Conflict, "Resolved outages cannot receive health-check requests.");
        var snapshots = await db.OutageImpactSnapshots.Where(snapshot =>
                snapshot.OutageId == outageId && request.NodeIds.Contains(snapshot.ImpactedNodeId) &&
                !snapshot.IsNotActuallyAffected)
            .Select(snapshot => snapshot.ImpactedNodeId).Distinct().ToListAsync(cancellationToken);
        if (snapshots.Count != request.NodeIds.Count)
            return new(InventoryResultCode.Invalid, "Health checks can target only currently affected inventory records.");
        if (await db.OutageHealthCheckRequests.AnyAsync(item => item.OutageId == outageId &&
            request.NodeIds.Contains(item.NodeId), cancellationToken))
            return new(InventoryResultCode.Conflict, "A health-check request already exists for one or more selected records.");
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        foreach (var nodeId in request.NodeIds)
        {
            var check = new OutageHealthCheckRequest
            {
                OutageId = outageId,
                NodeId = nodeId,
                RequestedByUserId = actorId.Value,
                RequestedAt = DateTimeOffset.UtcNow
            };
            db.OutageHealthCheckRequests.Add(check);
            AddControlRecord("health-check.requested", outageId, new { check.Id, check.NodeId });
        }
        await audit.RecordAsync(principal, outageId, "outage.health-check-request", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<IReadOnlyList<OutageHealthCheckRequestResponse>?> MyHealthChecksAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var requests = await (from request in db.OutageHealthCheckRequests.AsNoTracking()
                              join outage in db.Outages.AsNoTracking() on request.OutageId equals outage.Id
                              join node in db.Nodes.AsNoTracking() on request.NodeId equals node.Id
                              where !db.OutageHealthCheckResponses.Any(response =>
                                  response.RequestId == request.Id && response.RespondedByUserId == userId)
                              orderby request.RequestedAt
                              select new { Request = request, outage.Title, Node = node })
            .ToListAsync(cancellationToken);
        var result = new List<OutageHealthCheckRequestResponse>();
        foreach (var item in requests)
        {
            if (await CanVerifyNodeAsync(principal, item.Node.Id, cancellationToken))
                result.Add(new(item.Request.Id, item.Request.OutageId, item.Title, item.Node.Id,
                    item.Node.Name, item.Request.RequestedAt, null, null, null));
        }
        return result;
    }

    public virtual async Task<IReadOnlyList<OutageHealthCheckRequestResponse>?> GetHealthChecksAsync(
        ClaimsPrincipal principal, Guid outageId, CancellationToken cancellationToken)
    {
        if (await authorization.ResolveUserIdAsync(principal, cancellationToken) is null ||
            !(principal.IsInRole("SystemAdmin") || principal.IsInRole("IncidentAdmin") || principal.IsInRole("ServiceDesk")))
            return null;
        var outage = await db.Outages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == outageId, cancellationToken);
        if (outage is null || !await CanReadAllComponentsAsync(principal, outageId, cancellationToken)) return null;
        var requests = await (from request in db.OutageHealthCheckRequests.AsNoTracking()
                              join node in db.Nodes.AsNoTracking() on request.NodeId equals node.Id
                              where request.OutageId == outageId
                              orderby request.RequestedAt, node.Name
                              select new { Request = request, Node = node }).ToListAsync(cancellationToken);
        var result = new List<OutageHealthCheckRequestResponse>();
        foreach (var item in requests)
        {
            if (await authorization.GetAccessAsync(principal, item.Node.Id, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Read) continue;
            var responses = await (from response in db.OutageHealthCheckResponses.AsNoTracking()
                                   join user in db.Users.AsNoTracking() on response.RespondedByUserId equals user.Id
                                   where response.RequestId == item.Request.Id
                                   orderby response.RespondedAt
                                   select new
                                   {
                                       response.Result,
                                       response.Comments,
                                       response.RowVersion,
                                       user.DisplayName,
                                       response.RespondedAt
                                   }).ToListAsync(cancellationToken);
            if (responses.Count == 0)
            {
                result.Add(new(item.Request.Id, outageId, outage.Title, item.Node.Id, item.Node.Name,
                    item.Request.RequestedAt, null, null, null));
                continue;
            }
            result.AddRange(responses.Select(response => new OutageHealthCheckRequestResponse(
                item.Request.Id, outageId, outage.Title, item.Node.Id, item.Node.Name, item.Request.RequestedAt,
                (short)response.Result, response.Comments, response.RowVersion, response.DisplayName,
                response.RespondedAt)));
        }
        return result;
    }

    public virtual async Task<InventoryResult> SubmitHealthCheckAsync(
        ClaimsPrincipal principal, Guid requestId, SubmitOutageHealthCheckResponseRequest response,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(HealthCheckResult), response.Result) ||
            response.Comments?.Length > 2000 || (response.RowVersion is not null && response.RowVersion == 0))
            return new(InventoryResultCode.Invalid, "Provide a valid health check response.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var request = await db.OutageHealthCheckRequests.SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        if (request is null) return new(InventoryResultCode.NotFound);
        if (!await CanVerifyNodeAsync(principal, request.NodeId, cancellationToken))
            return new(InventoryResultCode.NotFound);
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        var existing = await db.OutageHealthCheckResponses.SingleOrDefaultAsync(item =>
            item.RequestId == requestId && item.RespondedByUserId == actorId, cancellationToken);
        if (existing is null && response.RowVersion is not null ||
            existing is not null && existing.RowVersion != response.RowVersion)
            return new(InventoryResultCode.Conflict, "This health check response changed. Reload it before saving.");
        if (existing is null)
        {
            existing = new OutageHealthCheckResponse
            {
                RequestId = requestId,
                RespondedByUserId = actorId!.Value,
                Result = (HealthCheckResult)response.Result,
                Comments = NormalizeOptional(response.Comments),
                RespondedAt = DateTimeOffset.UtcNow
            };
            db.OutageHealthCheckResponses.Add(existing);
        }
        else
        {
            existing.Result = (HealthCheckResult)response.Result;
            existing.Comments = NormalizeOptional(response.Comments);
            existing.RespondedAt = DateTimeOffset.UtcNow;
        }
        AddControlRecord("health-check.responded", request.OutageId, new { requestId, request.NodeId });
        await audit.RecordAsync(principal, request.OutageId, "outage.health-check-response", cancellationToken, requestId);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(InventoryResultCode.Conflict, "This health check response changed. Reload it before saving.");
        }
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: existing.Id);
    }

    public virtual async Task<IReadOnlyList<MaintenanceConflictResponse>?> PreviewMaintenanceAsync(
        ClaimsPrincipal principal, PreviewMaintenanceRequest request, CancellationToken cancellationToken)
    {
        if (request.NodeIds is null || request.NodeIds.Count == 0 || request.NodeIds.Count > 200 ||
            request.NodeIds.Distinct().Count() != request.NodeIds.Count ||
            request.EndsAt <= request.StartsAt || request.EndsAt - request.StartsAt > TimeSpan.FromDays(31))
            return null;
        if (await authorization.ResolveUserIdAsync(principal, cancellationToken) is null) return null;
        var nodes = await db.Nodes.Where(node => request.NodeIds.Contains(node.Id))
            .Select(node => new { node.Id, node.Name, node.NodeKind }).ToListAsync(cancellationToken);
        if (nodes.Count != request.NodeIds.Count) return null;
        foreach (var node in nodes)
        {
            if (await authorization.GetAccessAsync(principal, node.Id, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Reference)
                return null;
        }
        var conflicts = await (from snapshot in db.OutageImpactSnapshots.AsNoTracking()
                               join outage in db.Outages.AsNoTracking() on snapshot.OutageId equals outage.Id
                               join node in db.Nodes.AsNoTracking() on snapshot.ImpactedNodeId equals node.Id
                               where request.NodeIds.Contains(snapshot.ImpactedNodeId) && !snapshot.IsNotActuallyAffected &&
                                     outage.Type == OutageType.Planned &&
                                     outage.ResolvedAt == null && outage.StartsAt < request.EndsAt &&
                                     (outage.EndsAt == null || outage.EndsAt > request.StartsAt)
                               select new MaintenanceConflictResponse(outage.Id, outage.Type.ToString(), outage.StartsAt,
                                   outage.EndsAt, node.Id, node.Name, node.NodeKind.ToString()))
            .ToListAsync(cancellationToken);
        return conflicts.Distinct().OrderBy(conflict => conflict.StartsAt).ThenBy(conflict => conflict.NodeName).ToList();
    }

    private async Task<bool> CanManageAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) =>
        await authorization.ResolveUserIdAsync(principal, cancellationToken) is not null &&
        (principal.IsInRole("SystemAdmin") || principal.IsInRole("IncidentAdmin"));

    private async Task<bool> CanReadAllComponentsAsync(
        ClaimsPrincipal principal, Guid outageId, CancellationToken cancellationToken)
    {
        var ids = await db.OutageComponents.Where(component => component.OutageId == outageId)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        foreach (var nodeId in ids)
        {
            if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is not NodeAccessLevel access ||
                access < NodeAccessLevel.Read)
                return false;
        }
        return ids.Count > 0;
    }

    private async Task<bool> CanVerifyNodeAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return false;
        if (principal.IsInRole("SystemAdmin") || principal.IsInRole("IncidentAdmin")) return true;
        if (await db.NodeOwners.AnyAsync(owner => owner.NodeId == nodeId && owner.UserId == userId, cancellationToken))
            return true;
        return await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is NodeAccessLevel access &&
            access >= NodeAccessLevel.Write;
    }

    private async Task SetOutageSourcesAsync(
        Outage outage, IEnumerable<Guid> nodeIds, CancellationToken cancellationToken)
    {
        var status = StatusFor(outage.Severity, outage.Frequency);
        var now = DateTimeOffset.UtcNow;
        var correctedRoots = await db.OutageImpactSnapshots.Where(snapshot =>
                snapshot.OutageId == outage.Id && snapshot.RootNodeId == snapshot.ImpactedNodeId &&
                snapshot.IsNotActuallyAffected)
            .Select(snapshot => snapshot.RootNodeId).ToHashSetAsync(cancellationToken);
        var toCreate = new List<Guid>();
        foreach (var nodeId in nodeIds)
        {
            if (correctedRoots.Contains(nodeId)) continue;
            var existing = await db.NodeStatuses.SingleOrDefaultAsync(item => item.NodeId == nodeId &&
                !item.IsEffective && item.SourceType == "Outage" && item.SourceId == outage.Id &&
                item.EffectiveTo == null, cancellationToken);
            if (existing?.Status == status) continue;
            if (existing is not null) existing.EffectiveTo = now;
            toCreate.Add(nodeId);
        }
        await db.SaveChangesAsync(cancellationToken);
        foreach (var nodeId in toCreate)
        {
            db.NodeStatuses.Add(new NodeStatus
            {
                NodeId = nodeId,
                Status = status,
                SourceType = "Outage",
                SourceId = outage.Id,
                EffectiveFrom = now
            });
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EndOutageSourcesAsync(Guid outageId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sources = await db.NodeStatuses.Where(item => !item.IsEffective &&
            item.SourceType == "Outage" && item.SourceId == outageId && item.EffectiveTo == null)
            .ToListAsync(cancellationToken);
        foreach (var source in sources) source.EffectiveTo = now;
    }

    private async Task CaptureImpactSnapshotAsync(Outage outage, CancellationToken cancellationToken)
    {
        var existing = await db.OutageImpactSnapshots.Where(snapshot => snapshot.OutageId == outage.Id)
            .ToListAsync(cancellationToken);
        if (existing.Count > 0)
        {
            foreach (var snapshot in existing)
            {
                var snapshotStatus = StatusFor(outage.Severity, outage.Frequency);
                snapshot.Status = snapshot.HopDistance > 0 && snapshotStatus == HealthStatus.Outage &&
                    !await HasFullImpactPathAsync(snapshot.RootNodeId, snapshot.ImpactedNodeId, cancellationToken)
                    ? HealthStatus.Degraded
                    : snapshotStatus;
            }
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        var status = (short)StatusFor(outage.Severity, outage.Frequency);
        var rows = await db.Database.SqlQuery<ImpactSnapshotRow>($"""
            WITH RECURSIVE impact(root_node_id, node_id, propagated_status, hop_distance, path) AS (
                SELECT component.node_id, component.node_id, {status}::smallint, 0,
                    ARRAY[component.node_id]::uuid[]
                FROM outage_components component
                JOIN nodes source ON source.id = component.node_id AND source.deleted_at IS NULL
                WHERE component.outage_id = {outage.Id}
                UNION ALL
                SELECT impact.root_node_id, edge.target_node_id,
                    CASE
                        WHEN edge.relationship_type = 2 THEN impact.propagated_status
                        WHEN edge.edge_severity = 2 AND impact.propagated_status = 2 THEN 1::smallint
                        ELSE impact.propagated_status
                    END,
                    impact.hop_distance + 1, impact.path || edge.target_node_id
                FROM impact
                JOIN dependency_edges edge ON edge.source_node_id = impact.node_id
                JOIN nodes target ON target.id = edge.target_node_id AND target.deleted_at IS NULL
                WHERE edge.ended_at IS NULL AND edge.approval_status = 1
                    AND NOT edge.target_node_id = ANY(impact.path)
            )
            SELECT root_node_id AS "RootNodeId", node_id AS "ImpactedNodeId",
                MAX(propagated_status)::smallint AS "Status", MIN(hop_distance)::integer AS "HopDistance"
            FROM impact
            GROUP BY root_node_id, node_id
            """).ToListAsync(cancellationToken);
        foreach (var row in rows)
            db.OutageImpactSnapshots.Add(new OutageImpactSnapshot
            {
                OutageId = outage.Id,
                RootNodeId = row.RootNodeId,
                ImpactedNodeId = row.ImpactedNodeId,
                Status = (HealthStatus)row.Status,
                HopDistance = row.HopDistance
            });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> HasFullImpactPathAsync(Guid rootNodeId, Guid nodeId, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<bool>($"""
            WITH RECURSIVE paths(node_id, has_full_impact, path) AS (
                SELECT {rootNodeId}::uuid, true, ARRAY[{rootNodeId}::uuid]
                UNION ALL
                SELECT edge.target_node_id,
                    paths.has_full_impact AND (edge.edge_severity = 1 OR edge.relationship_type = 2),
                    paths.path || edge.target_node_id
                FROM paths
                JOIN dependency_edges edge ON edge.source_node_id = paths.node_id
                WHERE edge.ended_at IS NULL AND edge.approval_status = 1
                    AND NOT edge.target_node_id = ANY(paths.path)
            )
            SELECT EXISTS (SELECT 1 FROM paths WHERE node_id = {nodeId} AND has_full_impact) AS "Value"
            """).SingleAsync(cancellationToken);

    private void AddControlRecord<T>(string eventType, Guid aggregateId, T payload) =>
        db.DispatchControlRecords.Add(new DispatchControlRecord
        {
            EventType = eventType,
            AggregateId = aggregateId,
            Payload = JsonSerializer.Serialize(payload),
            CreatedAt = DateTimeOffset.UtcNow
        });

    private static bool Valid(CreateOutageRequest request) =>
        !string.IsNullOrWhiteSpace(request.Title) && request.Title.Trim().Length <= 160 &&
        (request.Description is null || request.Description.Length <= 4000) &&
        Enum.IsDefined(typeof(OutageType), request.Type) &&
        Enum.IsDefined(typeof(IncidentSeverity), request.Severity) &&
        Enum.IsDefined(typeof(IncidentFrequency), request.Frequency) &&
        request.StartsAt != default && (request.EndsAt is null || request.EndsAt > request.StartsAt) &&
        request.AffectedNodeIds is { Count: > 0 and <= 200 } &&
        request.AffectedNodeIds.Distinct().Count() == request.AffectedNodeIds.Count;

    private static bool Valid(UpdateOutageRequest request) =>
        request.RowVersion is not null && !string.IsNullOrWhiteSpace(request.Title) &&
        request.Title.Trim().Length <= 160 && (request.Description is null || request.Description.Length <= 4000) &&
        request.Severity is short severity && Enum.IsDefined(typeof(IncidentSeverity), severity) &&
        request.Frequency is short frequency && Enum.IsDefined(typeof(IncidentFrequency), frequency) &&
        (request.EndsAt is null || request.EndsAt > DateTimeOffset.UtcNow);

    private static HealthStatus StatusFor(IncidentSeverity severity, IncidentFrequency frequency) =>
        (short)severity * (short)frequency >= 4 ? HealthStatus.Outage : HealthStatus.Degraded;

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ImpactSnapshotRow(Guid RootNodeId, Guid ImpactedNodeId, short Status, int HopDistance);
}
