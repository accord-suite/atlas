using System.Data;
using System.Security.Claims;
using Accord.Infrastructure;
using Accord.Shared;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api;

public sealed class DemoState(DemoDbContext db, DemoAuthorization authorization)
{
    public async Task<DemoStatus> GetStatusAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var nodes = await db.Nodes.AsNoTracking().OrderBy(node => node.Id).ToListAsync(cancellationToken);
        var edges = await db.Dependencies.AsNoTracking().ToListAsync(cancellationToken);
        var settings = await db.Settings.AsNoTracking().SingleAsync(settings => settings.Id == 1, cancellationToken);
        var active = await db.Outages.AsNoTracking().Where(outage => outage.ResolvedAt == null).ToListAsync(cancellationToken);
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        var readableIds = nodes.Where(node => DemoAuthorization.PermissionFor(user, node.Id, grants) >= 2)
            .Select(node => node.Id).ToArray();
        var recent = await db.Outages.AsNoTracking()
            .Where(outage => outage.ResolvedAt != null && readableIds.Contains(outage.NodeId))
            .OrderByDescending(outage => outage.ResolvedAt).Take(20).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CreateStatus(nodes, edges, settings.OutageActive, active, recent, user, grants);
    }

    public async Task<DemoStatus> SetOutageAsync(bool active, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginMutationAsync(cancellationToken);
        var settings = await db.Settings.SingleAsync(settings => settings.Id == 1, cancellationToken);
        settings.OutageActive = active;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetStatusAsync(user, cancellationToken);
    }

    public async Task<string?> AddNodeAsync(CreateDemoServiceRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return "Name is required and must be at most 200 characters.";

        var layer = request.Kind switch
        {
            "TechComponent" => 1,
            "UserApplication" or "AutomatedProcess" or "ManualProcess" => 2,
            "BusinessService" or "BusinessCapability" => 3,
            _ => 0
        };
        if (layer == 0) return "Select a valid service kind.";
        if (!user.IsInRole("SystemAdmin") && layer == 3) return "Only a demo SystemAdmin can register business-layer nodes.";

        await using var transaction = await BeginMutationAsync(cancellationToken);
        if (await db.Nodes.AnyAsync(node => node.Name.ToLower() == name.ToLower(), cancellationToken))
            return "A demo service with that name already exists.";
        var node = new DemoNode { Id = Guid.CreateVersion7(), Name = name, Kind = request.Kind!, Layer = layer };
        db.Nodes.Add(node);
        if (user.IsInRole("FederatedPartner"))
            db.NodeGroupPermissions.Add(new DemoNodeGroupPermission { NodeId = node.Id, GroupKey = DemoAuthorization.PartnerGroup, AccessLevel = 4 });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<(string? Error, bool Forbidden)> AddEdgeAsync(CreateDemoEdgeRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginMutationAsync(cancellationToken);
        var nodes = await db.Nodes.AsNoTracking().Where(node => node.Id == request.SourceId || node.Id == request.TargetId)
            .ToListAsync(cancellationToken);
        var source = nodes.Find(node => node.Id == request.SourceId);
        var target = nodes.Find(node => node.Id == request.TargetId);
        if (source is null || target is null)
            return user.IsInRole("SystemAdmin") ? ("Select existing provider and consumer services.", false) : ("You cannot link these services.", true);
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        if (DemoAuthorization.PermissionFor(user, source.Id, grants) < 1 ||
            DemoAuthorization.PermissionFor(user, target.Id, grants) < 3)
            return ("You need reference access to the provider and write access to the consumer.", true);
        if (request.Severity is not ("Hard" or "Soft")) return ("Select a hard or soft dependency.", false);
        if (source.Layer > target.Layer) return ("A provider cannot be in a higher architecture layer than its consumer.", false);
        var edges = await db.Dependencies.AsNoTracking().ToListAsync(cancellationToken);
        if (source.Id == target.Id || HasPath(edges, target.Id, source.Id)) return ("This dependency would create a cycle.", false);
        if (edges.Any(edge => edge.SourceId == source.Id && edge.TargetId == target.Id))
            return ("This dependency already exists.", false);
        db.Dependencies.Add(new DemoDependency { SourceId = source.Id, TargetId = target.Id, Severity = request.Severity });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (null, false);
    }

    public async Task<DemoPermissionResult> SetGroupPermissionAsync(Guid nodeId, short accessLevel, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (accessLevel is < 0 or > 4) return DemoPermissionResult.Invalid;
        await using var transaction = await BeginMutationAsync(cancellationToken);
        if (!await db.Nodes.AnyAsync(node => node.Id == nodeId, cancellationToken))
            return user.IsInRole("SystemAdmin") ? DemoPermissionResult.NotFound : DemoPermissionResult.Forbidden;
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        if (DemoAuthorization.PermissionFor(user, nodeId, grants) < 4) return DemoPermissionResult.Forbidden;

        var permission = await db.NodeGroupPermissions.SingleOrDefaultAsync(
            grant => grant.NodeId == nodeId && grant.GroupKey == DemoAuthorization.PartnerGroup, cancellationToken);
        if (accessLevel == 0 && permission is not null) db.NodeGroupPermissions.Remove(permission);
        else if (accessLevel > 0 && permission is null)
            db.NodeGroupPermissions.Add(new DemoNodeGroupPermission { NodeId = nodeId, GroupKey = DemoAuthorization.PartnerGroup, AccessLevel = accessLevel });
        else if (permission is not null) permission.AccessLevel = accessLevel;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DemoPermissionResult.Updated;
    }

    public async Task<string?> AddIncidentAsync(CreateDemoIncidentRequest request, string actor, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 160)
            return "Title is required and must be at most 160 characters.";
        if (request.Severity is not ("Degraded" or "Outage"))
            return "Select degraded or outage severity.";

        await using var transaction = await BeginMutationAsync(cancellationToken);
        if (!await db.Nodes.AnyAsync(node => node.Id == request.NodeId, cancellationToken))
            return "Select an existing affected service.";
        db.Outages.Add(new DemoOutage
        {
            Id = Guid.CreateVersion7(),
            NodeId = request.NodeId,
            Title = title,
            Severity = request.Severity,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = actor
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<DemoIncidentResolution> ResolveIncidentAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginMutationAsync(cancellationToken);
        var incident = await db.Outages.SingleOrDefaultAsync(outage => outage.Id == id, cancellationToken);
        if (incident is null) return DemoIncidentResolution.NotFound;
        if (incident.ResolvedAt is not null) return DemoIncidentResolution.AlreadyResolved;
        incident.ResolvedAt = DateTimeOffset.UtcNow;
        incident.ResolvedBy = actor;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DemoIncidentResolution.Resolved;
    }

    public async Task<IReadOnlyList<DemoIncidentUpdateResponse>?> GetIncidentUpdatesAsync(
        Guid id, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var incident = await db.Outages.AsNoTracking().SingleOrDefaultAsync(outage => outage.Id == id, cancellationToken);
        if (incident is null) return null;
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        if (DemoAuthorization.PermissionFor(user, incident.NodeId, grants) < 2) return null;
        var updates = await db.IncidentUpdates.AsNoTracking().Where(update => update.IncidentId == id)
            .OrderBy(update => update.CreatedAt).ThenBy(update => update.Id)
            .Select(update => new DemoIncidentUpdateResponse(update.Id, update.Message, update.CreatedAt, update.CreatedBy))
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return updates;
    }

    public async Task<DemoIncidentUpdateResult> AddIncidentUpdateAsync(Guid id, string? message,
        string actor, CancellationToken cancellationToken)
    {
        var trimmed = message?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 2000) return DemoIncidentUpdateResult.Invalid;
        await using var transaction = await BeginMutationAsync(cancellationToken);
        var incident = await db.Outages.AsNoTracking().SingleOrDefaultAsync(outage => outage.Id == id, cancellationToken);
        if (incident is null) return DemoIncidentUpdateResult.NotFound;
        if (incident.ResolvedAt is not null) return DemoIncidentUpdateResult.AlreadyResolved;
        db.IncidentUpdates.Add(new DemoIncidentUpdate
        {
            Id = Guid.CreateVersion7(),
            IncidentId = id,
            Message = trimmed,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = actor
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DemoIncidentUpdateResult.Created;
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginMutationAsync(CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // Serialize graph validation and writes across API instances.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(617238201)", cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static bool HasPath(List<DemoDependency> edges, Guid start, Guid destination)
    {
        var pending = new Stack<Guid>();
        var visited = new HashSet<Guid>();
        pending.Push(start);
        while (pending.TryPop(out var current))
        {
            if (current == destination) return true;
            if (!visited.Add(current)) continue;
            foreach (var edge in edges.Where(edge => edge.SourceId == current))
                pending.Push(edge.TargetId);
        }
        return false;
    }

    private static DemoStatus CreateStatus(List<DemoNode> nodes, List<DemoDependency> edges, bool outageActive,
        List<DemoOutage> active, List<DemoOutage> recent, ClaimsPrincipal user, IReadOnlyDictionary<Guid, short> grants)
    {
        var databaseId = nodes.Single(node => node.IsDatabase).Id;
        var direct = nodes.ToDictionary(node => node.Id, _ => 0);
        if (outageActive) direct[databaseId] = 2;
        foreach (var incident in active)
            direct[incident.NodeId] = Math.Max(direct[incident.NodeId], incident.Severity == "Outage" ? 2 : 1);
        var effective = new Dictionary<Guid, int>(direct);
        var pending = new Queue<Guid>();
        foreach (var (nodeId, severity) in direct)
            if (severity > 0) pending.Enqueue(nodeId);
        while (pending.TryDequeue(out var current))
        {
            foreach (var edge in edges.Where(edge => edge.SourceId == current))
            {
                var propagated = edge.Severity == "Soft" ? Math.Min(effective[current], 1) : effective[current];
                if (propagated <= effective[edge.TargetId]) continue;
                effective[edge.TargetId] = propagated;
                pending.Enqueue(edge.TargetId);
            }
        }
        var permissions = nodes.ToDictionary(node => node.Id, node => DemoAuthorization.PermissionFor(user, node.Id, grants));
        return new DemoStatus(permissions[databaseId] >= 2 ? outageActive : null,
            nodes.Where(node => permissions[node.Id] >= 1)
                .Select(node => new DemoService(node.Id, node.Name, node.Kind,
                    permissions[node.Id] >= 2 ? StatusName(direct[node.Id]) : null,
                    StatusName(effective[node.Id]),
                    permissions[node.Id] >= 2 ? DemoAuthorization.AccessName(permissions[node.Id]) : null)).ToArray(),
            edges.Where(edge => permissions[edge.SourceId] >= 1 && permissions[edge.TargetId] >= 2)
                .Select(edge => new DemoEdge(edge.SourceId, edge.TargetId, edge.Severity)).ToArray(),
            active.Concat(recent).Where(outage => permissions[outage.NodeId] >= 2).OrderByDescending(outage => outage.CreatedAt)
                .Select(outage => new DemoIncident(outage.Id, outage.NodeId, outage.Title, outage.Severity,
                    outage.CreatedAt, outage.CreatedBy, outage.ResolvedAt, outage.ResolvedBy)).ToArray());
    }

    private static string StatusName(int severity) => severity switch { 2 => "Outage", 1 => "Degraded", _ => "Healthy" };
}

public enum DemoIncidentResolution { Resolved, NotFound, AlreadyResolved }
public enum DemoPermissionResult { Updated, Invalid, NotFound, Forbidden }
public enum DemoIncidentUpdateResult { Created, Invalid, NotFound, AlreadyResolved }
