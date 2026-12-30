using System.Security.Claims;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class OrgUnitAdministrationService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    public virtual async Task<OrgUnitAdministrationResponse?> ListAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        var orgUnits = await db.OrgUnits.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new AdminOrgUnit(item.Id, item.Name)).ToListAsync(cancellationToken);
        var groups = await (from grp in db.Groups.AsNoTracking()
                            join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                            orderby grp.Name
                            select new AdminGroup(grp.Id, grp.OrgUnitId, grp.Name, grp.CanCreateNodes))
            .ToListAsync(cancellationToken);
        var users = await db.Users.AsNoTracking().OrderBy(user => user.DisplayName)
            .Select(user => new InventoryUserOption(user.Id, user.DisplayName)).ToListAsync(cancellationToken);
        return new(orgUnits, groups, users);
    }

    public virtual async Task<InventoryResult> SaveOrgUnitAsync(
        ClaimsPrincipal principal, Guid? id, SaveOrgUnitRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Org unit name '{request.Name}' must be nonempty, at most 200 characters, and contain no control characters.");
        var org = id is Guid orgId ? await db.OrgUnits.SingleOrDefaultAsync(item => item.Id == orgId, cancellationToken) : null;
        if (id is not null && org is null) return new(InventoryResultCode.NotFound, $"Org unit ID '{id}' was not found.");
        if (org is not null && request.ExpectedName is null)
            return new(InventoryResultCode.Invalid, "The original org unit name is required when editing.");
        if (org is not null && org.Name != request.ExpectedName)
            return new(InventoryResultCode.Conflict, $"Org unit '{request.ExpectedName}' changed. Reload it before saving.");
        var normalizedName = await db.Database.SqlQuery<string>($"""SELECT lower(btrim({name})) AS "Value" """).SingleAsync(cancellationToken);
        if (await db.OrgUnits.AnyAsync(item => item.Id != id && item.Name.Trim().ToLower() == normalizedName, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Org unit name '{name}' is already in use.");
        if (org is null)
        {
            org = new OrgUnit();
            db.OrgUnits.Add(org);
        }
        org.Name = name;
        await audit.RecordAsync(principal, org.Id, id is null ? "org-unit.create" : "org-unit.edit", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: org.Id);
    }

    public virtual async Task<InventoryResult> SaveGroupAsync(
        ClaimsPrincipal principal, Guid? id, SaveGroupRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Group name '{request.Name}' must be nonempty, at most 200 characters, and contain no control characters.");
        if (request.OrgUnitId is not Guid orgId || !await db.OrgUnits.AnyAsync(org => org.Id == orgId, cancellationToken))
            return new(InventoryResultCode.Invalid, $"Org unit ID '{request.OrgUnitId}' was not found.");
        if (request.CanCreateNodes is null)
            return new(InventoryResultCode.Invalid, "Specify whether the group can create components.");
        var group = id is Guid groupId ? await db.Groups.SingleOrDefaultAsync(item => item.Id == groupId, cancellationToken) : null;
        if (id is not null && group is null) return new(InventoryResultCode.NotFound, $"Group ID '{id}' was not found.");
        if (group is not null && group.OrgUnitId != orgId)
            return new(InventoryResultCode.Invalid, $"Group ID '{id}' cannot be moved to org unit ID '{orgId}'.");
        if (group is not null && (request.ExpectedName is null || request.ExpectedCanCreateNodes is null))
            return new(InventoryResultCode.Invalid, "The original group name and creation permission are required when editing.");
        if (group is not null && (group.Name != request.ExpectedName || group.CanCreateNodes != request.ExpectedCanCreateNodes))
            return new(InventoryResultCode.Conflict, $"Group '{request.ExpectedName}' changed. Reload it before saving.");
        var normalizedName = await db.Database.SqlQuery<string>($"""SELECT lower(btrim({name})) AS "Value" """).SingleAsync(cancellationToken);
        if (await db.Groups.AnyAsync(item => item.Id != id && item.OrgUnitId == orgId &&
            item.Name.Trim().ToLower() == normalizedName, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Group name '{name}' is already in use in org unit ID '{orgId}'.");
        if (group is null)
        {
            group = new Group { OrgUnitId = orgId };
            db.Groups.Add(group);
        }
        group.Name = name;
        group.CanCreateNodes = request.CanCreateNodes.Value;
        await audit.RecordAsync(principal, group.Id, id is null ? "group.create" : "group.edit", cancellationToken, orgId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: group.Id);
    }
}
