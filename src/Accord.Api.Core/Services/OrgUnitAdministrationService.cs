using System.Security.Claims;
using System.Net.Mail;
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
            .Select(item => new AdminOrgUnit(item.Id, item.Name, item.ParentOrgUnitId)).ToListAsync(cancellationToken);
        var groups = await (from grp in db.Groups.AsNoTracking()
                            join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                            orderby grp.Name
                            select new AdminGroup(grp.Id, grp.OrgUnitId, grp.Name, grp.CanCreateNodes, grp.ExternalSourceKey))
            .ToListAsync(cancellationToken);
        var users = await db.Users.AsNoTracking().OrderBy(user => user.DisplayName)
            .Select(user => new AdminUser(user.Id, user.DisplayName, user.Email, user.ExternalSubjectId, user.PartnerOutageAlerts)).ToListAsync(cancellationToken);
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
        if (org is not null && (org.Name != request.ExpectedName || org.ParentOrgUnitId != request.ExpectedParentOrgUnitId))
            return new(InventoryResultCode.Conflict, $"Org unit '{request.ExpectedName}' changed. Reload it before saving.");
        if (request.ParentOrgUnitId is Guid parentId)
        {
            var parents = await db.OrgUnits.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.ParentOrgUnitId, cancellationToken);
            if (!parents.ContainsKey(parentId))
                return new(InventoryResultCode.Invalid, $"Parent org unit ID '{parentId}' was not found.");
            var visited = new HashSet<Guid>();
            Guid? current = parentId;
            while (current is Guid currentId)
            {
                if (currentId == id || !visited.Add(currentId))
                    return new(InventoryResultCode.Invalid, $"Parent org unit ID '{parentId}' would create a hierarchy cycle.");
                if (!parents.TryGetValue(currentId, out current))
                    return new(InventoryResultCode.Invalid, $"Parent hierarchy for org unit ID '{parentId}' is invalid.");
            }
        }
        var normalizedName = await db.Database.SqlQuery<string>($"""SELECT lower(btrim({name})) AS "Value" """).SingleAsync(cancellationToken);
        if (await db.OrgUnits.AnyAsync(item => item.Id != id && item.Name.Trim().ToLower() == normalizedName, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Org unit name '{name}' is already in use.");
        if (org is null)
        {
            org = new OrgUnit();
            db.OrgUnits.Add(org);
        }
        org.Name = name;
        org.ParentOrgUnitId = request.ParentOrgUnitId;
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
        var sourceKey = string.IsNullOrWhiteSpace(request.ExternalSourceKey) ? null : request.ExternalSourceKey.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Group name '{request.Name}' must be nonempty, at most 200 characters, and contain no control characters.");
        if (sourceKey is not null && (sourceKey.Length > 200 || sourceKey.Any(char.IsControl)))
            return new(InventoryResultCode.Invalid, $"External group key '{request.ExternalSourceKey}' must be at most 200 characters without control characters.");
        if (request.OrgUnitId is not Guid orgId || !await db.OrgUnits.AnyAsync(org => org.Id == orgId, cancellationToken))
            return new(InventoryResultCode.Invalid, $"Org unit ID '{request.OrgUnitId}' was not found.");
        if (request.CanCreateNodes is null)
            return new(InventoryResultCode.Invalid, "Specify whether the group can create components.");
        var group = id is Guid groupId ? await db.Groups.SingleOrDefaultAsync(item => item.Id == groupId, cancellationToken) : null;
        if (id is not null && group is null) return new(InventoryResultCode.NotFound, $"Group ID '{id}' was not found.");
        if (group is not null && (request.ExpectedName is null || request.ExpectedCanCreateNodes is null || request.ExpectedOrgUnitId is null))
            return new(InventoryResultCode.Invalid, "The original group name, org unit and creation permission are required when editing.");
        if (group is not null && (group.Name != request.ExpectedName || group.CanCreateNodes != request.ExpectedCanCreateNodes ||
                                  group.OrgUnitId != request.ExpectedOrgUnitId || group.ExternalSourceKey != request.ExpectedExternalSourceKey))
            return new(InventoryResultCode.Conflict, $"Group '{request.ExpectedName}' changed. Reload it before saving.");
        if (group is not null && group.OrgUnitId != orgId && !request.ConfirmMove)
            return new(InventoryResultCode.Invalid, $"Confirm moving group '{group.Name}' to org unit ID '{orgId}'; memberships and component grants remain unchanged.");
        var normalizedName = await db.Database.SqlQuery<string>($"""SELECT lower(btrim({name})) AS "Value" """).SingleAsync(cancellationToken);
        if (await db.Groups.AnyAsync(item => item.Id != id && item.OrgUnitId == orgId &&
            item.Name.Trim().ToLower() == normalizedName, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Group name '{name}' is already in use in org unit ID '{orgId}'.");
        if (sourceKey is not null && await db.Groups.AnyAsync(item => item.Id != id && item.ExternalSourceKey == sourceKey, cancellationToken))
            return new(InventoryResultCode.Conflict, $"External group key '{sourceKey}' is already assigned.");
        if (group is null)
        {
            group = new Group { OrgUnitId = orgId };
            db.Groups.Add(group);
        }
        group.Name = name;
        group.OrgUnitId = orgId;
        group.CanCreateNodes = request.CanCreateNodes.Value;
        group.ExternalSourceKey = sourceKey;
        await audit.RecordAsync(principal, group.Id, id is null ? "group.create" : "group.edit", cancellationToken, orgId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: group.Id);
    }

    public virtual async Task<InventoryResult> DeleteOrgUnitAsync(ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var actor = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actor is null || !principal.IsInRole("SystemAdmin"))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var org = await db.OrgUnits.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (org is null) return new(InventoryResultCode.NotFound, $"Org unit ID '{id}' was not found.");
        if (await db.OrgUnits.AnyAsync(item => item.ParentOrgUnitId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Org unit '{org.Name}' contains child org units. Move or delete them first.");
        if (await db.Groups.AnyAsync(item => item.OrgUnitId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Org unit '{org.Name}' contains groups. Move or delete them first.");
        if (await db.Nodes.IgnoreQueryFilters().AnyAsync(item => item.OrgUnitId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Org unit '{org.Name}' contains components and cannot be deleted.");
        org.DeletedAt = DateTimeOffset.UtcNow;
        org.DeletedByUserId = actor;
        await audit.RecordAsync(principal, id, "org-unit.delete", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: id);
    }

    public virtual async Task<InventoryResult> DeleteGroupAsync(ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var actor = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actor is null || !principal.IsInRole("SystemAdmin"))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var group = await db.Groups.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (group is null) return new(InventoryResultCode.NotFound, $"Group ID '{id}' was not found.");
        if (await db.GroupMembers.AnyAsync(item => item.GroupId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Group '{group.Name}' has members. Remove them before deleting it.");
        if (await db.NodeGroupPermissions.AnyAsync(item => item.GroupId == id, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Group '{group.Name}' has component access grants. Remove them before deleting it.");
        group.DeletedAt = DateTimeOffset.UtcNow;
        group.DeletedByUserId = actor;
        await audit.RecordAsync(principal, id, "group.delete", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: id);
    }

    public virtual async Task<InventoryResult> SaveUserAsync(
        ClaimsPrincipal principal, Guid? id, SaveAdminUserRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var actor = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (actor is null || !principal.IsInRole("SystemAdmin"))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var name = request.DisplayName?.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        var subject = string.IsNullOrWhiteSpace(request.ExternalSubjectId) ? null : request.ExternalSubjectId.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Display name '{request.DisplayName}' must be nonempty and at most 200 characters without control characters.");
        if (email is not null && (email.Length > 256 || !MailAddress.TryCreate(email, out var address) || address.Address != email))
            return new(InventoryResultCode.Invalid, $"Email '{request.Email}' is not a valid email address of at most 256 characters.");
        if (subject is not null && (subject.Length > 200 || subject.Any(char.IsControl)))
            return new(InventoryResultCode.Invalid, $"External subject ID '{request.ExternalSubjectId}' must be at most 200 characters without control characters.");
        var user = id is Guid userId ? await db.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken) : null;
        if (id is not null && user is null) return new(InventoryResultCode.NotFound, $"User ID '{id}' was not found.");
        if (user is not null && request.Expected is null)
            return new(InventoryResultCode.Invalid, "The original user values are required when editing.");
        if (user is not null && (request.Expected!.Id != user.Id || request.Expected.DisplayName != user.DisplayName ||
                                 request.Expected.Email != user.Email || request.Expected.ExternalSubjectId != user.ExternalSubjectId ||
                                 request.Expected.PartnerOutageAlerts != user.PartnerOutageAlerts))
            return new(InventoryResultCode.Conflict, $"User '{user.DisplayName}' changed. Reload before saving.");
        var alerts = request.PartnerOutageAlerts ?? user?.PartnerOutageAlerts ?? false;
        if (alerts && email is null)
            return new(InventoryResultCode.Invalid, "Enter an email address for federated partner outage alerts.");
        if (user?.Id == actor && user.ExternalSubjectId != subject)
            return new(InventoryResultCode.Invalid, "You cannot change your own external subject ID.");
        if (subject is not null && await db.Users.AnyAsync(item => item.Id != id && item.ExternalSubjectId == subject, cancellationToken))
            return new(InventoryResultCode.Conflict, $"External subject ID '{subject}' is already assigned.");
        if (user is null) { user = new User(); db.Users.Add(user); }
        user.DisplayName = name;
        user.Email = email;
        user.ExternalSubjectId = subject;
        user.PartnerOutageAlerts = alerts;
        await audit.RecordAsync(principal, user.Id, id is null ? "user.create" : "user.edit", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: user.Id);
    }
}
