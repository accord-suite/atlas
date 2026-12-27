using System.Security.Claims;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public sealed record GroupMembersResult(InventoryResultCode Code, IReadOnlyList<Guid>? UserIds = null);

public class GroupMembershipService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    public virtual async Task<GroupMembersResult> GetMembersAsync(
        ClaimsPrincipal principal, Guid groupId, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden);
        var groupExists = await (from grp in db.Groups.AsNoTracking()
                                 join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                                 where grp.Id == groupId select grp.Id).AnyAsync(cancellationToken);
        if (!groupExists) return new(InventoryResultCode.NotFound);
        var userIds = await (from member in db.GroupMembers.AsNoTracking()
                             join user in db.Users.AsNoTracking() on member.UserId equals user.Id
                             where member.GroupId == groupId orderby user.Id select user.Id).ToListAsync(cancellationToken);
        return new(InventoryResultCode.Success, userIds);
    }

    public virtual async Task<InventoryResult> SetMembershipAsync(
        ClaimsPrincipal principal, Guid groupId, Guid userId, bool member, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var groupExists = await (from grp in db.Groups.AsNoTracking()
                                 join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                                 where grp.Id == groupId select grp.Id).AnyAsync(cancellationToken);
        if (!groupExists || !await db.Users.AnyAsync(user => user.Id == userId, cancellationToken))
            return new(InventoryResultCode.NotFound);
        var existing = await db.GroupMembers.SingleOrDefaultAsync(
            item => item.GroupId == groupId && item.UserId == userId, cancellationToken);
        if (member && existing is null) db.GroupMembers.Add(new GroupMember { GroupId = groupId, UserId = userId });
        else if (!member && existing is not null) db.GroupMembers.Remove(existing);
        await audit.RecordAsync(principal, groupId, member ? "group.member.add" : "group.member.remove", cancellationToken, userId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }
}
