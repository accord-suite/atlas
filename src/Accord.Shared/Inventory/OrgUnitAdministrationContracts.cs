namespace Accord.Shared.Inventory;

public sealed record AdminOrgUnit(Guid Id, string Name);
public sealed record AdminGroup(Guid Id, Guid OrgUnitId, string Name, bool CanCreateNodes);
public sealed record OrgUnitAdministrationResponse(
    IReadOnlyList<AdminOrgUnit> OrgUnits, IReadOnlyList<AdminGroup> Groups, IReadOnlyList<InventoryUserOption> Users);
public sealed record OrgUnitAdministrationIdResponse(Guid Id);
public sealed record SaveOrgUnitRequest(string? Name, string? ExpectedName);
public sealed record SaveGroupRequest(
    Guid? OrgUnitId, string? Name, bool? CanCreateNodes, string? ExpectedName, bool? ExpectedCanCreateNodes);
