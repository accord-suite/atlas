using System.Security.Claims;
using Accord.Infrastructure;
using Accord.Shared;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class DemoGraphService(DemoDbContext db, DemoAuthorization authorization, DemoMutationLock mutationLock, DemoStatusService status)
{
    public virtual async Task<(DemoStatus? Status, string? Error)> CreateServiceAsync(
        CreateDemoServiceRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var error = await AddNodeAsync(request, user, cancellationToken);
        return error is null ? (await status.GetStatusAsync(user, cancellationToken), null) : (null, error);
    }

    public virtual async Task<(DemoStatus? Status, string? Error, bool Forbidden)> CreateDependencyAsync(
        CreateDemoEdgeRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var result = await AddEdgeAsync(request, user, cancellationToken);
        return result.Error is null ? (await status.GetStatusAsync(user, cancellationToken), null, false) : (null, result.Error, result.Forbidden);
    }

    public virtual async Task<(DemoPermissionResult Result, DemoStatus? Status)> UpdatePartnerAccessAsync(
        Guid id, short accessLevel, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var result = await SetGroupPermissionAsync(id, accessLevel, user, cancellationToken);
        return (result, result == DemoPermissionResult.Updated ? await status.GetStatusAsync(user, cancellationToken) : null);
    }

    public virtual async Task<string?> AddNodeAsync(CreateDemoServiceRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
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

        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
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

    public virtual async Task<(string? Error, bool Forbidden)> AddEdgeAsync(CreateDemoEdgeRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
        var nodes = await db.Nodes.AsNoTracking().Where(node => node.Id == request.SourceId || node.Id == request.TargetId)
            .ToListAsync(cancellationToken);
        var source = nodes.Find(node => node.Id == request.SourceId);
        var target = nodes.Find(node => node.Id == request.TargetId);
        if (source is null || target is null)
            return user.IsInRole("SystemAdmin") ? ("Select an existing upstream provider and downstream consumer.", false) : ("You cannot link these services.", true);
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        if (authorization.PermissionFor(user, source.Id, grants) < 1 ||
            authorization.PermissionFor(user, target.Id, grants) < 3)
            return ("You need reference access to the upstream provider and write access to the downstream consumer.", true);
        if (request.Severity is not ("Hard" or "Soft")) return ("Select a hard or soft dependency.", false);
        if (source.Layer > target.Layer) return ("An upstream provider cannot be in a higher architecture layer than its downstream consumer.", false);
        var edges = await db.Dependencies.AsNoTracking().ToListAsync(cancellationToken);
        if (source.Id == target.Id || HasPath(edges, target.Id, source.Id)) return ("This dependency would create a cycle.", false);
        if (edges.Any(edge => edge.SourceId == source.Id && edge.TargetId == target.Id))
            return ("This dependency already exists.", false);
        db.Dependencies.Add(new DemoDependency { SourceId = source.Id, TargetId = target.Id, Severity = request.Severity });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (null, false);
    }

    public virtual async Task<DemoPermissionResult> SetGroupPermissionAsync(Guid nodeId, short accessLevel, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (accessLevel is < 0 or > 4) return DemoPermissionResult.Invalid;
        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
        if (!await db.Nodes.AnyAsync(node => node.Id == nodeId, cancellationToken))
            return user.IsInRole("SystemAdmin") ? DemoPermissionResult.NotFound : DemoPermissionResult.Forbidden;
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        if (authorization.PermissionFor(user, nodeId, grants) < 4) return DemoPermissionResult.Forbidden;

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
}

public enum DemoPermissionResult { Updated, Invalid, NotFound, Forbidden }
