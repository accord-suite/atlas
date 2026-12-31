namespace Accord.Domain.Inventory;

public enum DependencySeverity : short { Hard = 1, Soft = 2 }
public enum DependencyApprovalStatus : short { ProposedByDept = 0, Approved = 1, FlaggedForReview = 2 }
public enum DependencyRelationshipType : short { DependsOn = 1, HostedOn = 2 }
public enum DependencyRequestDirection : short { None = 0, SourceToTarget = 1, TargetToSource = 2, Bidirectional = 3 }

public class DependencyEdge
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid SourceNodeId { get; set; }
    public Guid TargetNodeId { get; set; }
    public DependencySeverity Severity { get; set; } = DependencySeverity.Hard;
    public DependencyApprovalStatus ApprovalStatus { get; set; } = DependencyApprovalStatus.ProposedByDept;
    public string? Notes { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DependencyRelationshipType RelationshipType { get; set; } = DependencyRelationshipType.DependsOn;
    public DependencyRequestDirection RequestDirection { get; set; }
    public string? NetworkProtocol { get; set; }
    public int? NetworkPort { get; set; }
    public string? EncryptionRequirement { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public Guid? EndedByUserId { get; set; }
    public uint RowVersion { get; set; }
}

public class NodeStatus
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid NodeId { get; set; }
    public HealthStatus Status { get; set; }
    public string SourceType { get; set; } = "";
    public Guid SourceId { get; set; }
    public bool IsEffective { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
}
