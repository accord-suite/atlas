using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public sealed class VisibleInventoryNode
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public NodeKind NodeKind { get; init; }
    public bool CanRead { get; init; }
}

public class NodeAuthorizationService(InventoryDbContext db)
{
    internal static bool IsInventoryManager(ClaimsPrincipal principal) =>
        principal.IsInRole("SystemAdmin") || principal.IsInRole("ITAnalyst");

    public virtual IQueryable<VisibleInventoryNode> VisibleNodes(ClaimsPrincipal principal, Guid userId)
    {
        var privileged = IsInventoryManager(principal) || principal.IsInRole("IncidentAdmin") ||
                         principal.IsInRole("ServiceDesk") || principal.IsInRole("GovernanceAdmin");
        return VisibleNodes(userId, privileged);
    }

    public IQueryable<VisibleInventoryNode> MemberNodes(Guid userId) => VisibleNodes(userId, false);

    private IQueryable<VisibleInventoryNode> VisibleNodes(Guid userId, bool privileged)
    {
        return from node in db.Nodes.AsNoTracking()
               join nodeOrg in db.OrgUnits.AsNoTracking() on node.OrgUnitId equals nodeOrg.Id
               let grant = (from permission in db.NodeGroupPermissions.AsNoTracking()
                            join grp in db.Groups.AsNoTracking() on permission.GroupId equals grp.Id
                            join groupOrg in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals groupOrg.Id
                            join member in db.GroupMembers.AsNoTracking() on grp.Id equals member.GroupId
                            where permission.NodeId == node.Id && member.UserId == userId
                            select (short?)permission.AccessLevel).Max() ?? 0
               where privileged || node.VisibilityTier == VisibilityTier.Internal ||
                     node.VisibilityTier == VisibilityTier.Public || grant >= (short)NodeAccessLevel.Reference
               select new VisibleInventoryNode
               {
                   Id = node.Id,
                   Name = node.Name,
                   NodeKind = node.NodeKind,
                   CanRead = privileged || node.VisibilityTier == VisibilityTier.Internal ||
                             node.VisibilityTier == VisibilityTier.Public || grant >= (short)NodeAccessLevel.Read
               };
    }

    public virtual async Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var subject = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(subject)) return null;
        return await db.Users.AsNoTracking().Where(user => user.ExternalSubjectId == subject)
            .Select(user => (Guid?)user.Id).SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async Task<NodeAccessLevel?> GetAccessAsync(
        ClaimsPrincipal principal, Guid nodeId, CancellationToken cancellationToken)
    {
        var userId = await ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var node = await (from item in db.Nodes.AsNoTracking()
                          join org in db.OrgUnits.AsNoTracking() on item.OrgUnitId equals org.Id
                          where item.Id == nodeId
                          select new { item.Id, item.VisibilityTier })
            .SingleOrDefaultAsync(cancellationToken);
        if (node is null) return null;
        if (principal.IsInRole("SystemAdmin")) return NodeAccessLevel.Owner;

        var access = await (from permission in db.NodeGroupPermissions.AsNoTracking()
                            join grp in db.Groups.AsNoTracking() on permission.GroupId equals grp.Id
                            join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                            join member in db.GroupMembers.AsNoTracking() on grp.Id equals member.GroupId
                            where permission.NodeId == nodeId && member.UserId == userId.Value
                            select (short?)permission.AccessLevel)
            .MaxAsync(cancellationToken) ?? 0;
        if (principal.IsInRole("ITAnalyst")) access = Math.Max(access, (short)NodeAccessLevel.Write);
        if (node.VisibilityTier is VisibilityTier.Internal or VisibilityTier.Public ||
            principal.IsInRole("IncidentAdmin") || principal.IsInRole("ServiceDesk") ||
            principal.IsInRole("GovernanceAdmin"))
            access = Math.Max(access, (short)NodeAccessLevel.Read);
        return access == 0 ? null : (NodeAccessLevel)access;
    }

    public virtual async Task<bool> IsSystemAdminAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) =>
        principal.IsInRole("SystemAdmin") && await ResolveUserIdAsync(principal, cancellationToken) is not null;

    public virtual async Task<bool> CanCreateAsync(
        ClaimsPrincipal principal, Guid orgUnitId, Guid? ownerGroupId, ArchitectureLayer layer,
        CancellationToken cancellationToken)
    {
        var userId = await ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return false;
        if (!await db.OrgUnits.AnyAsync(org => org.Id == orgUnitId, cancellationToken)) return false;
        if (ownerGroupId is not null && !await db.Groups.AnyAsync(
                group => group.Id == ownerGroupId && group.OrgUnitId == orgUnitId, cancellationToken))
            return false;
        if (IsInventoryManager(principal)) return true;
        if (layer == ArchitectureLayer.Business || ownerGroupId is null) return false;
        return await (from grp in db.Groups.AsNoTracking()
                      join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                      join member in db.GroupMembers.AsNoTracking() on grp.Id equals member.GroupId
                      where grp.Id == ownerGroupId && grp.OrgUnitId == orgUnitId &&
                            grp.CanCreateNodes && member.UserId == userId.Value
                      select grp.Id).AnyAsync(cancellationToken);
    }
}
