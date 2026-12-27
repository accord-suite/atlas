namespace Accord.Shared.Inventory;

public sealed record NodeReferenceResponse(Guid Id, string Name, string NodeKind, string? EffectiveStatus);

public sealed record NodeDetailsResponse(
    Guid Id, string Name, string NodeKind, string? EffectiveStatus, Guid OrgUnitId,
    string Environment, string LifecycleStage, string CriticalityTier, string VisibilityTier,
    string? PublicDisplayName, string? Description, string? ServiceUrl, string? DocumentationUrl,
    string? KnowledgebaseUrl, string? CodeRepoUrl);

public sealed record CreateNodeRequest(
    string? Name, short NodeKind, Guid OrgUnitId, short Environment, short LifecycleStage,
    short CriticalityTier, Guid? OwnerGroupId);
public sealed record CreateNodeResponse(Guid Id);
public sealed record RenameNodeRequest(string? Name);
public sealed record SetNodeVisibilityRequest(short? VisibilityTier);
public sealed record SetNodeGroupAccessRequest(short AccessLevel);
