using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public sealed record NotificationPreferenceResult(
    InventoryResultCode Code, NotificationPreferenceResponse? Preference = null,
    DateTimeOffset? MutedUntil = null, string? Error = null);
public sealed record OutageMuteStateResult(
    InventoryResultCode Code, OutageMuteStateResponse? State = null, string? Error = null);

public class InventoryNotificationPreferenceService(
    InventoryDbContext db,
    NodeAuthorizationService authorization)
{
    public virtual async Task<NotificationPreferenceResult> GetAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        if (!await db.Nodes.AnyAsync(node => node.Id == nodeId, cancellationToken))
            return new(InventoryResultCode.NotFound);
        if (!await CanReadOrOwnAsync(principal, actorId.Value, nodeId, cancellationToken))
            return new(InventoryResultCode.Forbidden, Error: "Read access to this inventory record is required.");
        var preference = await db.NodeNotificationSubscriptions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.NodeId == nodeId && item.UserId == actorId, cancellationToken);
        return new(InventoryResultCode.Success, new NotificationPreferenceResponse(
            nodeId, preference?.OutageEmailEnabled ?? true, preference?.HealthCheckEmailEnabled ?? true));
    }

    public virtual async Task<NotificationPreferenceResult> UpdateAsync(
        ClaimsPrincipal principal, Guid nodeId, UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        var result = await GetAsync(principal, nodeId, cancellationToken);
        if (result.Code != InventoryResultCode.Success) return result;
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO node_notification_subscriptions
                (node_id, user_id, outage_email_enabled, health_check_email_enabled)
            VALUES
                ({nodeId}, {actorId!.Value}, {request.OutageEmailEnabled}, {request.HealthCheckEmailEnabled})
            ON CONFLICT (node_id, user_id) DO UPDATE SET
                outage_email_enabled = EXCLUDED.outage_email_enabled,
                health_check_email_enabled = EXCLUDED.health_check_email_enabled
            """, cancellationToken);
        return new(InventoryResultCode.Success,
            new NotificationPreferenceResponse(nodeId, request.OutageEmailEnabled, request.HealthCheckEmailEnabled));
    }

    public virtual async Task<NotificationPreferenceResult> MuteOutageAsync(
        ClaimsPrincipal principal, Guid outageId, MuteOutageNotificationsRequest request,
        CancellationToken cancellationToken)
    {
        if (request.MutedUntil is DateTimeOffset until && until <= DateTimeOffset.UtcNow)
            return new(InventoryResultCode.Invalid, Error: "A mute must expire in the future or be indefinite.");
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        var nodeIds = await db.OutageComponents.AsNoTracking().Where(component => component.OutageId == outageId)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        if (nodeIds.Count == 0) return new(InventoryResultCode.NotFound);
        var allowed = false;
        foreach (var nodeId in nodeIds)
        {
            if (await CanReadOrOwnAsync(principal, actorId.Value, nodeId, cancellationToken))
            {
                allowed = true;
                break;
            }
        }
        if (!allowed) return new(InventoryResultCode.Forbidden, Error: "Read access to an affected inventory record is required.");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO outage_mutes (outage_id, user_id, muted_until, created_at)
            VALUES ({outageId}, {actorId.Value}, {request.MutedUntil}, {DateTimeOffset.UtcNow})
            ON CONFLICT (outage_id, user_id) DO UPDATE SET
                muted_until = EXCLUDED.muted_until,
                created_at = EXCLUDED.created_at
            """, cancellationToken);
        return new(InventoryResultCode.Success, MutedUntil: request.MutedUntil);
    }

    public virtual async Task<OutageMuteStateResult> GetOutageMuteAsync(
        ClaimsPrincipal principal, Guid outageId, CancellationToken cancellationToken)
    {
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        var nodeIds = await db.OutageComponents.AsNoTracking().Where(component => component.OutageId == outageId)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        if (nodeIds.Count == 0) return new(InventoryResultCode.NotFound);
        var allowed = false;
        foreach (var nodeId in nodeIds)
        {
            if (await CanReadOrOwnAsync(principal, actorId.Value, nodeId, cancellationToken))
            {
                allowed = true;
                break;
            }
        }
        if (!allowed)
            return new(InventoryResultCode.Forbidden, Error: "Read access to an affected inventory record is required.");

        var mute = await db.OutageMutes.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OutageId == outageId && item.UserId == actorId.Value, cancellationToken);
        var isMuted = mute is not null && (mute.MutedUntil is null || mute.MutedUntil > DateTimeOffset.UtcNow);
        return new(InventoryResultCode.Success,
            new OutageMuteStateResponse(outageId, isMuted, mute?.MutedUntil));
    }

    public virtual async Task<InventoryResult> UnmuteOutageAsync(
        ClaimsPrincipal principal, Guid outageId, CancellationToken cancellationToken)
    {
        var actorId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actorId is null) return new(InventoryResultCode.Forbidden);
        var nodeIds = await db.OutageComponents.AsNoTracking().Where(component => component.OutageId == outageId)
            .Select(component => component.NodeId).ToListAsync(cancellationToken);
        if (nodeIds.Count == 0) return new(InventoryResultCode.NotFound);
        var allowed = false;
        foreach (var nodeId in nodeIds)
        {
            if (await CanReadOrOwnAsync(principal, actorId.Value, nodeId, cancellationToken))
            {
                allowed = true;
                break;
            }
        }
        if (!allowed) return new(InventoryResultCode.Forbidden, "Read access to an affected inventory record is required.");
        await db.OutageMutes.Where(mute => mute.OutageId == outageId && mute.UserId == actorId)
            .ExecuteDeleteAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    private async Task<bool> CanReadOrOwnAsync(
        ClaimsPrincipal principal, Guid userId, Guid nodeId, CancellationToken cancellationToken)
    {
        if (await authorization.GetAccessAsync(principal, nodeId, cancellationToken) is NodeAccessLevel access &&
            access >= NodeAccessLevel.Read)
            return true;
        return await db.NodeOwners.AnyAsync(owner =>
            owner.NodeId == nodeId && owner.UserId == userId, cancellationToken);
    }
}
