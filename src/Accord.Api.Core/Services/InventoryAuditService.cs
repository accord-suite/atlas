using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;

namespace Accord.Api.Core.Services;

public class InventoryAuditService(InventoryDbContext db, NodeAuthorizationService authorization)
{
    public virtual async Task RecordAsync(
        ClaimsPrincipal principal, Guid targetId, string action, CancellationToken cancellationToken, Guid? relatedId = null)
    {
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken)
            ?? throw new InvalidOperationException("An active actor is required for inventory audit.");
        db.InventoryAuditRecords.Add(new InventoryAuditRecord
        {
            ActorUserId = userId,
            TargetId = targetId,
            RelatedId = relatedId,
            Action = action,
            CreatedAt = DateTimeOffset.UtcNow
        });
    }
}
