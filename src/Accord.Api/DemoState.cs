using System.Data;
using Accord.Infrastructure;
using Accord.Shared;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api;

public sealed class DemoState(DemoDbContext db)
{
    public async Task<DemoStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var nodes = await db.Nodes.AsNoTracking().OrderBy(node => node.Id).ToListAsync(cancellationToken);
        var edges = await db.Dependencies.AsNoTracking().ToListAsync(cancellationToken);
        var settings = await db.Settings.AsNoTracking().SingleAsync(settings => settings.Id == 1, cancellationToken);
        var active = await db.Outages.AsNoTracking().Where(outage => outage.ResolvedAt == null).ToListAsync(cancellationToken);
        var recent = await db.Outages.AsNoTracking().Where(outage => outage.ResolvedAt != null)
            .OrderByDescending(outage => outage.ResolvedAt).Take(20).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CreateStatus(nodes, edges, settings.OutageActive, active, recent);
    }

    public async Task<DemoStatus> SetOutageAsync(bool active, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginMutationAsync(cancellationToken);
        var settings = await db.Settings.SingleAsync(settings => settings.Id == 1, cancellationToken);
        settings.OutageActive = active;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetStatusAsync(cancellationToken);
    }

    public async Task<string?> AddNodeAsync(CreateDemoServiceRequest request, bool isAdmin, CancellationToken cancellationToken)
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
        if (!isAdmin && layer == 3) return "Only a demo SystemAdmin can register business-layer nodes.";

        await using var transaction = await BeginMutationAsync(cancellationToken);
        if (await db.Nodes.AnyAsync(node => node.Name.ToLower() == name.ToLower(), cancellationToken))
            return "A demo service with that name already exists.";
        db.Nodes.Add(new DemoNode { Id = Guid.CreateVersion7(), Name = name, Kind = request.Kind!, Layer = layer });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<string?> AddEdgeAsync(CreateDemoEdgeRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginMutationAsync(cancellationToken);
        var nodes = await db.Nodes.AsNoTracking().Where(node => node.Id == request.SourceId || node.Id == request.TargetId)
            .ToListAsync(cancellationToken);
        var source = nodes.Find(node => node.Id == request.SourceId);
        var target = nodes.Find(node => node.Id == request.TargetId);
        if (source is null || target is null) return "Select existing provider and consumer services.";
        if (request.Severity is not ("Hard" or "Soft")) return "Select a hard or soft dependency.";
        if (source.Layer > target.Layer) return "A provider cannot be in a higher architecture layer than its consumer.";
        var edges = await db.Dependencies.AsNoTracking().ToListAsync(cancellationToken);
        if (source.Id == target.Id || HasPath(edges, target.Id, source.Id)) return "This dependency would create a cycle.";
        if (edges.Any(edge => edge.SourceId == source.Id && edge.TargetId == target.Id))
            return "This dependency already exists.";
        db.Dependencies.Add(new DemoDependency { SourceId = source.Id, TargetId = target.Id, Severity = request.Severity });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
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
        List<DemoOutage> active, List<DemoOutage> recent)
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
        return new DemoStatus(outageActive,
            nodes.Select(node => new DemoService(node.Id, node.Name, node.Kind,
                StatusName(direct[node.Id]), StatusName(effective[node.Id]))).ToArray(),
            edges.Select(edge => new DemoEdge(edge.SourceId, edge.TargetId, edge.Severity)).ToArray(),
            active.Concat(recent).OrderByDescending(outage => outage.CreatedAt)
                .Select(outage => new DemoIncident(outage.Id, outage.NodeId, outage.Title, outage.Severity,
                    outage.CreatedAt, outage.CreatedBy, outage.ResolvedAt, outage.ResolvedBy)).ToArray());
    }

    private static string StatusName(int severity) => severity switch { 2 => "Outage", 1 => "Degraded", _ => "Healthy" };
}

public enum DemoIncidentResolution { Resolved, NotFound, AlreadyResolved }
