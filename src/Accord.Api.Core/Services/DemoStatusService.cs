using System.Data;
using System.Security.Claims;
using Accord.Infrastructure;
using Accord.Shared;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class DemoStatusService(DemoDbContext db, DemoAuthorization authorization, DemoMutationLock mutationLock)
{
    public virtual async Task<DemoStatus> GetStatusAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var nodes = await db.Nodes.AsNoTracking().OrderBy(node => node.Id).ToListAsync(cancellationToken);
        var edges = await db.Dependencies.AsNoTracking().ToListAsync(cancellationToken);
        var settings = await db.Settings.AsNoTracking().SingleAsync(settings => settings.Id == 1, cancellationToken);
        var active = await db.Outages.AsNoTracking().Where(outage => outage.ResolvedAt == null).ToListAsync(cancellationToken);
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        var readableIds = nodes.Where(node => authorization.PermissionFor(user, node.Id, grants) >= 2)
            .Select(node => node.Id).ToArray();
        var recent = await db.Outages.AsNoTracking()
            .Where(outage => outage.ResolvedAt != null && readableIds.Contains(outage.NodeId))
            .OrderByDescending(outage => outage.ResolvedAt).Take(20).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CreateStatus(nodes, edges, settings.OutageActive, active, recent, user, grants);
    }

    public virtual async Task<DemoStatus> SetOutageAsync(bool active, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
        var settings = await db.Settings.SingleAsync(settings => settings.Id == 1, cancellationToken);
        settings.OutageActive = active;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetStatusAsync(user, cancellationToken);
    }

    private DemoStatus CreateStatus(List<DemoNode> nodes, List<DemoDependency> edges, bool outageActive,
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
        var permissions = nodes.ToDictionary(node => node.Id, node => authorization.PermissionFor(user, node.Id, grants));
        return new DemoStatus(permissions[databaseId] >= 2 ? outageActive : null,
            nodes.Where(node => permissions[node.Id] >= 1)
                .Select(node => new DemoService(node.Id, node.Name, node.Kind,
                    permissions[node.Id] >= 2 ? StatusName(direct[node.Id]) : null,
                    StatusName(effective[node.Id]),
                    permissions[node.Id] >= 2 ? authorization.AccessName(permissions[node.Id]) : null)).ToArray(),
            edges.Where(edge => permissions[edge.SourceId] >= 1 && permissions[edge.TargetId] >= 2)
                .Select(edge => new DemoEdge(edge.SourceId, edge.TargetId, edge.Severity)).ToArray(),
            active.Concat(recent).Where(outage => permissions[outage.NodeId] >= 2).OrderByDescending(outage => outage.CreatedAt)
                .Select(outage => new DemoIncident(outage.Id, outage.NodeId, outage.Title, outage.Severity,
                    outage.CreatedAt, outage.CreatedBy, outage.ResolvedAt, outage.ResolvedBy)).ToArray());
    }

    private static string StatusName(int severity) => severity switch { 2 => "Outage", 1 => "Degraded", _ => "Healthy" };
}
