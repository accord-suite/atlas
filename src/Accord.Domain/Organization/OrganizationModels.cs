using Accord.Domain.Inventory;

namespace Accord.Domain.Organization;

public class OrgUnit : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid? ParentOrgUnitId { get; set; }
    public string Name { get; set; } = "";
}

public class User : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string DisplayName { get; set; } = "";
    public string? Email { get; set; }
    public string? ExternalSubjectId { get; set; }
    public bool PartnerOutageAlerts { get; set; }
}

public class Group : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid OrgUnitId { get; set; }
    public string Name { get; set; } = "";
    public string? ExternalSourceKey { get; set; }
    public bool CanCreateNodes { get; set; }
}

public class GroupMember
{
    public Guid GroupId { get; set; }
    public Guid UserId { get; set; }
}

public class NodeGroupPermission
{
    public Guid NodeId { get; set; }
    public Guid GroupId { get; set; }
    public NodeAccessLevel AccessLevel { get; set; }
}

public class NodeOwner
{
    public Guid NodeId { get; set; }
    public Guid UserId { get; set; }
    public NodeOwnerType OwnerType { get; set; }
}
