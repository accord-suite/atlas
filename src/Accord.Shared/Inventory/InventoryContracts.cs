using System.Text.Json;
using System.Text.Json.Serialization;

namespace Accord.Shared.Inventory;

public sealed record NodeReferenceResponse(Guid Id, string Name, string NodeKind, string? EffectiveStatus);
public sealed record InventoryListItemResponse(
    Guid Id, string Name, string NodeKind, string? EffectiveStatus,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OrgUnitName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Environment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LifecycleStage,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Owners,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? LifecycleOptionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? NeedsApproval = null);
public sealed record OperationalNodeResponse(
    Guid Id, string Name, string NodeKind, string? DirectStatus, string? EffectiveStatus,
    string? KnowledgebaseUrl, string? TicketCategoryQueue, string? SupportTier, string? Aliases,
    IReadOnlyList<NodeOwnerResponse>? Owners, short? TechnologySublayer = null, short? CriticalityTier = null);

public sealed record DirectoryNodeResponse(
    Guid Id, string Name, string NodeKind, string? EffectiveStatus,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CanRead,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Aliases,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TicketCategoryQueue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DirectoryApplicationProfile? Application,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DirectoryIntegrationProfile? Integration);

public sealed record DirectoryApplicationProfile(
    string? TargetState, string? Vendor, bool HasSupportContract, bool? WafEnabled,
    bool? InternetFacing, string? DataResidency);

public sealed record DirectoryIntegrationProfile(
    string? InterfaceType, string? Direction, string? Frequency, string? Volume,
    string? DataFormat, string? SlaWindow);

public sealed record NodeDetailsResponse(
    Guid Id, string Name, string NodeKind, string? DirectStatus, string? EffectiveStatus, Guid OrgUnitId,
    string Environment, string LifecycleStage, string CriticalityTier, string VisibilityTier,
    string? PublicDisplayName, string? Description, string? ServiceUrl, string? DocumentationUrl,
    string? KnowledgebaseUrl, string? CodeRepoUrl, uint RowVersion, string AccessLevel,
    IReadOnlyList<NodeOwnerResponse> Owners, NodeProfileResponse? Profile, IReadOnlyList<TaxonomyOptionResponse> Tags,
    JsonElement CustomAttributes, ComponentMetadata? ComponentMetadata = null, bool NeedsApproval = false);
public sealed record NodeActionRequest(uint? RowVersion);

public sealed record ComponentMetadata(
    Guid? ComponentTypeId, Guid? ManagementId, Guid? SolutionTypeId, Guid? LifecycleOptionId,
    Guid? FitId, string? EnvironmentName, string? TechnicalContact);

public sealed record NodeOwnerResponse(Guid UserId, string Name, string? Email, short OwnerType);
public sealed record OwnerAssignment(Guid UserId, short OwnerType);
public sealed record InventoryUserOption(Guid Id, string Name);
public sealed record InventoryGroupOption(Guid Id, string Name, Guid OrgUnitId, string OrgUnitName);
public sealed record NodeGroupAccessOption(Guid Id, string Name, Guid OrgUnitId, string OrgUnitName, short? AccessLevel);
public sealed record InventoryOrgUnitOption(Guid Id, string Name);
public sealed record InventoryOptionsResponse(
    IReadOnlyList<InventoryGroupOption> Groups, IReadOnlyList<InventoryOrgUnitOption> OrgUnits);
public sealed record CreateNodeRequest(
    string? Name, short NodeKind, Guid OrgUnitId, short Environment, short LifecycleStage,
    short CriticalityTier, Guid? OwnerGroupId, Guid? UpstreamProviderId = null,
    short UpstreamSeverity = 1, short UpstreamRelationshipType = 1, ComponentMetadata? ComponentMetadata = null,
    string? Description = null, string? ServiceUrl = null, string? DocumentationUrl = null, string? CodeRepoUrl = null);
public sealed record CreateNodeResponse(Guid Id);
public sealed record InventoryImportRequest(string? Csv, IReadOnlyList<string>? ConfirmedOrgUnits = null);
public sealed record InventoryImportRow(int Line, string Name, IReadOnlyList<string> Errors, Guid? Id = null);
public sealed record InventoryImportResponse(
    IReadOnlyList<InventoryImportRow> Rows, bool CanImport, bool Imported, IReadOnlyList<string> NewOrgUnits);
public sealed record UpdateNodeRequest(
    uint? RowVersion, string? Name, short? Environment, short? LifecycleStage, short? CriticalityTier,
    string? PublicDisplayName, string? Description, string? ServiceUrl, string? DocumentationUrl,
    string? KnowledgebaseUrl, string? CodeRepoUrl, IReadOnlyList<OwnerAssignment>? Owners,
    ComponentMetadata? ComponentMetadata = null);
public sealed record RetireNodeRequest(uint? RowVersion);
public sealed record DependencyResponse(
    Guid Id, Guid ProviderNodeId, string ProviderName, string ProviderKind, Guid ConsumerNodeId,
    string ConsumerName, string ConsumerKind, short Severity, short ApprovalStatus, short? RelationshipType,
    short? RequestDirection, string? Notes, string? NetworkProtocol, int? NetworkPort, uint RowVersion,
    bool? ProviderRetired = null, bool? ConsumerRetired = null, string? EncryptionRequirement = null);
public sealed record DependencyMapResponse(
    IReadOnlyList<NodeReferenceResponse> Nodes, IReadOnlyList<DependencyResponse> Edges, bool IsPartial);
public sealed record RecordedStatusInterval(DateTimeOffset StartsAt, DateTimeOffset? EndsAt);
public sealed record ComponentStatusResponse(NodeReferenceResponse Component, IReadOnlyList<NodeReferenceResponse> Upstream,
    IReadOnlyList<Guid> ReadableNodeIds, IReadOnlyList<RecordedStatusInterval> ManualIntervals);
public sealed record DependencyMapPageResponse(
    IReadOnlyList<NodeReferenceResponse> Nodes, IReadOnlyList<DependencyResponse> Edges, Guid? NextCursor);
public sealed record CreateDependencyResponse(Guid Id);
public sealed record CreateDependencyRequest(
    Guid ProviderNodeId, short Severity = 1, short RelationshipType = 1, short RequestDirection = 0,
    string? Notes = null, string? NetworkProtocol = null, int? NetworkPort = null, string? EncryptionRequirement = null);
public sealed record UpdateDependencyRequest(
    uint? RowVersion, Guid? ProviderNodeId, short? Severity, short? RelationshipType,
    short? RequestDirection, string? Notes, string? NetworkProtocol, int? NetworkPort, string? EncryptionRequirement = null);
public sealed record UpdateDependencyApprovalRequest(short ApprovalStatus);
public sealed record SetNodeStatusRequest(short? Status);
public sealed record NodeStatusHistoryEntry(
    string Status, string SourceType, bool IsEffective, DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo);
public sealed record VendorOption(Guid Id, string Name);
public sealed record CreateVendorRequest(string? Name, string? ContactName, string? ContactEmail, string? Notes);
public sealed record CreateVendorResponse(Guid Id);
public sealed record VendorDetailsResponse(Guid Id, string Name, string? ContactName, string? ContactEmail, string? Notes, uint RowVersion);
public sealed record UpdateVendorRequest(uint? RowVersion, string? Name, string? ContactName, string? ContactEmail, string? Notes);
public sealed record NodeProfileResponse(ApplicationProfileData? Application, IntegrationProfileData? Integration, ComponentProfileData? Component);
public sealed record UpdateProfileRequest(uint? RowVersion, NodeProfileResponse? Profile);
public sealed record TaxonomyPresetResponse(Guid Id, string Code, string Name, string Version, bool IsBuiltIn, bool IsActive);
public sealed record TaxonomyOptionResponse(Guid Id, Guid PresetId, short OptionGroup, string Code, string Name);
public sealed record UiLabelResponse(string EntityKey, string SingularLabel, string PluralLabel);
public sealed record CustomFieldResponse(short TargetNodeKind, string Key, string Label, short DataType,
    string? OptionsJson, string? SectionGroup, bool IsRequired);
public sealed record ComponentOptionResponse(Guid Id, string Group, string Name, short? Behavior, int SortOrder, bool IsActive);
public sealed record SaveComponentOptionRequest(string? Group, string? Name, short? Behavior, int SortOrder, bool IsActive);
public sealed record HostingTypeRuleResponse(Guid HostTypeId, Guid HostedTypeId);
public sealed record HostingDefaultCandidate(Guid Id, uint RowVersion, string HostName, string HostedName);
public sealed record HostingDefaultSelection(Guid Id, uint RowVersion);
public sealed record ApplyHostingDefaultsRequest(IReadOnlyList<HostingDefaultSelection>? Relationships);
public sealed record TaxonomyResponse(IReadOnlyList<TaxonomyPresetResponse> Presets, IReadOnlyList<TaxonomyOptionResponse> Options,
    IReadOnlyList<UiLabelResponse> Labels, IReadOnlyList<CustomFieldResponse> CustomFields,
    IReadOnlyList<ComponentOptionResponse> ComponentOptions, IReadOnlyList<HostingTypeRuleResponse> HostingTypeRules);
public sealed record CreateTaxonomyPresetRequest(string? Code, string? Name, string? Version);
public sealed record CreateTaxonomyOptionRequest(short? OptionGroup, string? Code, string? Name);
public sealed record CreateTaxonomyResponse(Guid Id);
public sealed record SetNodeTagsRequest(uint? RowVersion, IReadOnlyList<Guid>? OptionIds);

public sealed class ApplicationProfileData
{
    public Guid? VendorId { get; set; }
    public bool HasSupportContract { get; set; }
    public string? DeploymentMethod { get; set; }
    public string? TargetState { get; set; }
    public decimal? AssessmentScore { get; set; }
    public string? TechnicalFit { get; set; }
    public string? StandardsStatus { get; set; }
    public bool IsCentrallyManaged { get; set; }
    public bool? WafEnabled { get; set; }
    public bool? InternetFacing { get; set; }
    public string? DataResidency { get; set; }
    public string? Rto { get; set; }
    public string? Rpo { get; set; }
    public string? TicketCategoryQueue { get; set; }
    public string? SupportTier { get; set; }
    public string? Aliases { get; set; }
}
public sealed class IntegrationProfileData
{
    public string? InterfaceType { get; set; }
    public string? Direction { get; set; }
    public string? Frequency { get; set; }
    public string? Volume { get; set; }
    public string? DataFormat { get; set; }
    public decimal? AssessmentScore { get; set; }
    public string? SlaWindow { get; set; }
}
public sealed class ComponentProfileData
{
    private short? _technologySublayer;
    [JsonIgnore]
    public bool TechnologySublayerSpecified { get; private set; }
    public short? TechnologySublayer
    {
        get => _technologySublayer;
        set { _technologySublayer = value; TechnologySublayerSpecified = true; }
    }
    public string? HostnameOrFqdn { get; set; }
    public string? IpOrSubnet { get; set; }
    public string? OsPlatform { get; set; }
    public string? HostingLocation { get; set; }
    public string? PatchWindow { get; set; }
    public string? MonitoringUrl { get; set; }
}
public sealed record RenameNodeRequest(string? Name);
public sealed record SetNodeVisibilityRequest(short? VisibilityTier, uint? RowVersion = null);
public sealed record SetNodeGroupAccessRequest(short AccessLevel);
public sealed record SetNodeGroupAccessCheckedRequest(short? AccessLevel, short? ExpectedAccessLevel);
public sealed record PublicStatusServiceResponse(string Name, string Status);
public sealed record PublicStatusPreviewResponse(
    DateTimeOffset GeneratedAt, IReadOnlyList<PublicStatusServiceResponse> Services);
