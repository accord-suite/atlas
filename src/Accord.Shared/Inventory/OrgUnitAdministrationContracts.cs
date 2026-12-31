namespace Accord.Shared.Inventory;

public sealed record AdminOrgUnit(Guid Id, string Name, Guid? ParentOrgUnitId);
public sealed record AdminGroup(Guid Id, Guid OrgUnitId, string Name, bool CanCreateNodes, string? ExternalSourceKey);
public sealed record AdminUser(Guid Id, string DisplayName, string? Email, string? ExternalSubjectId, bool PartnerOutageAlerts = false);
public sealed record OrgUnitAdministrationResponse(
    IReadOnlyList<AdminOrgUnit> OrgUnits, IReadOnlyList<AdminGroup> Groups, IReadOnlyList<AdminUser> Users);
public sealed record OrgUnitAdministrationIdResponse(Guid Id);
public sealed record SaveOrgUnitRequest(string? Name, string? ExpectedName, Guid? ParentOrgUnitId = null, Guid? ExpectedParentOrgUnitId = null);
public sealed record SaveGroupRequest(
    Guid? OrgUnitId, string? Name, bool? CanCreateNodes, string? ExpectedName, bool? ExpectedCanCreateNodes,
    Guid? ExpectedOrgUnitId = null, bool ConfirmMove = false,
    string? ExternalSourceKey = null, string? ExpectedExternalSourceKey = null);
public sealed record SaveAdminUserRequest(string? DisplayName, string? Email, string? ExternalSubjectId, AdminUser? Expected,
    bool? PartnerOutageAlerts = null);
