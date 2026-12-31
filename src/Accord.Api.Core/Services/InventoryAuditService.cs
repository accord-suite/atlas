using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class InventoryAuditService(InventoryDbContext db, NodeAuthorizationService authorization)
{
    public Task RecordNodeChangeAsync(ClaimsPrincipal principal, Node node, string action, CancellationToken cancellationToken)
    {
        if (principal.IsInRole("FederatedPartner")) node.NeedsApproval = true;
        return RecordAsync(principal, node.Id, action, cancellationToken);
    }

    public virtual async Task RecordAsync(
        ClaimsPrincipal principal, Guid targetId, string action, CancellationToken cancellationToken, Guid? relatedId = null)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken)
            ?? throw new InvalidOperationException("An active actor is required for inventory audit.");
        db.InventoryAuditRecords.Add(new InventoryAuditRecord
        {
            ActorUserId = userId,
            ActorRole = principal.IsInRole("FederatedPartner") ? "FederatedPartner" : principal.FindFirst(ClaimTypes.Role)?.Value,
            TargetId = targetId,
            RelatedId = relatedId,
            Action = action,
            CreatedAt = DateTimeOffset.UtcNow
        });
    }

    public async Task RecordSystemAsync(
        Guid actorUserId, Guid targetId, string action, CancellationToken cancellationToken, Guid? relatedId = null)
    {
        if (!await db.Users.AnyAsync(user => user.Id == actorUserId, cancellationToken))
            throw new InvalidOperationException("The configured worker audit actor is not an active inventory user.");
        db.InventoryAuditRecords.Add(new InventoryAuditRecord
        {
            ActorUserId = actorUserId,
            TargetId = targetId,
            RelatedId = relatedId,
            Action = action,
            CreatedAt = DateTimeOffset.UtcNow
        });
    }
}
