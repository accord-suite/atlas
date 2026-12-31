using System.Text.Json;

namespace Accord.Domain.Inventory;

public class Node : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public ArchitectureLayer ArchitectureLayer { get; set; }
    public NodeKind NodeKind { get; set; }
    public EnvironmentType Environment { get; set; }
    public LifecycleStage LifecycleStage { get; set; }
    public Guid OrgUnitId { get; set; }
    public string Name { get; set; } = "";
    public string? PublicDisplayName { get; set; }
    public string? Description { get; set; }
    public CriticalityTier CriticalityTier { get; set; }
    public VisibilityTier VisibilityTier { get; set; } = VisibilityTier.Restricted;
    public DataClassification? DataClassification { get; set; }
    public string? AuthMethod { get; set; }
    public string? HostingType { get; set; }
    public string? ServiceUrl { get; set; }
    public string? DocumentationUrl { get; set; }
    public string? KnowledgebaseUrl { get; set; }
    public string? CodeRepoUrl { get; set; }
    public Guid? ComponentTypeId { get; set; }
    public Guid? ManagementId { get; set; }
    public Guid? SolutionTypeId { get; set; }
    public Guid? LifecycleOptionId { get; set; }
    public Guid? FitId { get; set; }
    public string? EnvironmentName { get; set; }
    public string? TechnicalContact { get; set; }
    public JsonDocument CustomAttributes { get; set; } = JsonDocument.Parse("{}");
    public DateTimeOffset? LastVerifiedAt { get; set; }
    public bool NeedsApproval { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint RowVersion { get; set; }
}
