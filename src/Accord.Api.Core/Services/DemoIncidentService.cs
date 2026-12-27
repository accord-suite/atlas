using System.Data;
using System.Security.Claims;
using Accord.Infrastructure;
using Accord.Shared;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class DemoIncidentService(DemoDbContext db, DemoAuthorization authorization, DemoMutationLock mutationLock, DemoStatusService status)
{
    public virtual async Task<(DemoStatus? Status, string? Error)> CreateIncidentAsync(
        CreateDemoIncidentRequest request, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var error = await AddIncidentAsync(request, user.FindFirst(ClaimTypes.NameIdentifier)?.Value!, cancellationToken);
        return error is null ? (await status.GetStatusAsync(user, cancellationToken), null) : (null, error);
    }

    public virtual async Task<(DemoIncidentResolution Result, DemoStatus? Status)> ResolveAsync(
        Guid id, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var result = await ResolveIncidentAsync(id, user.FindFirst(ClaimTypes.NameIdentifier)?.Value!, cancellationToken);
        return (result, result == DemoIncidentResolution.Resolved ? await status.GetStatusAsync(user, cancellationToken) : null);
    }

    public virtual Task<DemoIncidentUpdateResult> CreateUpdateAsync(
        Guid id, string? message, ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AddIncidentUpdateAsync(id, message, user.FindFirst(ClaimTypes.NameIdentifier)?.Value!, cancellationToken);

    public virtual async Task<string?> AddIncidentAsync(CreateDemoIncidentRequest request, string actor, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 160)
            return "Title is required and must be at most 160 characters.";
        if (request.Severity is not ("Degraded" or "Outage"))
            return "Select degraded or outage severity.";

        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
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

    public virtual async Task<DemoIncidentResolution> ResolveIncidentAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
        var incident = await db.Outages.SingleOrDefaultAsync(outage => outage.Id == id, cancellationToken);
        if (incident is null) return DemoIncidentResolution.NotFound;
        if (incident.ResolvedAt is not null) return DemoIncidentResolution.AlreadyResolved;
        incident.ResolvedAt = DateTimeOffset.UtcNow;
        incident.ResolvedBy = actor;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return DemoIncidentResolution.Resolved;
    }

    public virtual async Task<IReadOnlyList<DemoIncidentUpdateResponse>?> GetIncidentUpdatesAsync(
        Guid id, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var incident = await db.Outages.AsNoTracking().SingleOrDefaultAsync(outage => outage.Id == id, cancellationToken);
        if (incident is null) return null;
        var grants = await authorization.LoadGrantsAsync(user, cancellationToken);
        if (authorization.PermissionFor(user, incident.NodeId, grants) < 2) return null;
        var updates = await db.IncidentUpdates.AsNoTracking().Where(update => update.IncidentId == id)
            .OrderBy(update => update.CreatedAt).ThenBy(update => update.Id)
            .Select(update => new DemoIncidentUpdateResponse(update.Id, update.Message, update.CreatedAt, update.CreatedBy))
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return updates;
    }

    public virtual async Task<DemoIncidentUpdateResult> AddIncidentUpdateAsync(Guid id, string? message,
        string actor, CancellationToken cancellationToken)
    {
        var trimmed = message?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 2000) return DemoIncidentUpdateResult.Invalid;
        await using var transaction = await mutationLock.BeginMutationAsync(cancellationToken);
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
}

public enum DemoIncidentResolution { Resolved, NotFound, AlreadyResolved }
public enum DemoIncidentUpdateResult { Created, Invalid, NotFound, AlreadyResolved }
