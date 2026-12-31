using System.Net;
using System.Globalization;
using System.Text.Json;
using Accord.Shared.Inventory;
using Accord.Web.Components;
using Accord.Web.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Accord.Web.Pages;

public partial class Inventory
{
    [Inject] private InventoryApiService Api { get; set; } = default!;
    [Inject] private DemoApiService Sessions { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IJSRuntime Js { get; set; } = default!;
    [Parameter] public Guid? NodeId { get; set; }
    [SupplyParameterFromQuery(Name = "upstreamNodeId")] public string? UpstreamNodeId { get; set; }
    [SupplyParameterFromQuery(Name = "returnTo")] public string? ReturnTo { get; set; }
    [SupplyParameterFromQuery(Name = "kind")] public string? CreateKind { get; set; }

    private sealed record Choice(short Value, string Label, string Key);
    private static readonly Choice[] Kinds = [new(1, "Technology component", "TechComponent"), new(2, "User application", "UserApplication"), new(3, "Automated process", "AutomatedProcess"), new(4, "Manual process", "ManualProcess"), new(5, "Business service", "BusinessService"), new(6, "Business capability", "BusinessCapability")];
    private static readonly Choice[] Environments = [new(1, "Production", "Prod"), new(2, "Staging", "Staging"), new(3, "Test", "Test"), new(4, "Development", "Dev")];
    private static readonly Choice[] Lifecycles = [new(0, "Proposed", "Proposed"), new(1, "Active", "Active"), new(2, "Retiring", "Retiring"), new(3, "Retired", "Retired")];
    private static readonly Choice[] Criticalities = [new(1, "Tier 1: Mission critical", "Tier1MissionCritical"), new(2, "Tier 2: High", "Tier2High"), new(3, "Tier 3: Moderate", "Tier3Moderate"), new(4, "Tier 4: Low", "Tier4Low")];
    private static readonly Choice[] Visibilities = [new(0, "Restricted", "Restricted"), new(1, "Internal", "Internal"), new(2, "Public", "Public")];
    private readonly HashSet<Guid> _technicalOwners = [];
    private readonly HashSet<Guid> _businessOwners = [];
    private readonly HashSet<Guid> _selectedTags = [];
    private readonly HashSet<string> _dirtySections = [];
    private readonly HashSet<Guid> _selectedHostingCandidates = [];
    private readonly Dictionary<string, string> _customValues = [];
    private List<NodeReferenceResponse> _nodes = [];
    private List<InventoryListItemResponse> _inventory = [];
    private List<DependencyResponse> _dependencies = [];
    private string _dependencySearch = "";
    private List<NodeStatusHistoryEntry> _statusHistory = [];
    private List<InventoryUserOption> _ownerOptions = [];
    private List<NodeGroupAccessOption> _groupAccessOptions = [];
    private List<VendorOption> _vendors = [];
    private List<HostingDefaultCandidate> _hostingCandidates = [];
    private bool _hostingCandidatesLoaded;
    private DependencyResponse? _editingDependency;
    private InventoryOptionsResponse? _options;
    private TaxonomyResponse? _taxonomy;
    private InventoryNodeView? _node;
    private NodeProfileResponse? _profile;
    private VendorDetailsResponse? _vendorDetails;
    private string? _error;
    private string? _message;
    private string _search = "", _newName = "", _editName = "", _editDisplay = "", _editDescription = "";
    private string _kindFilter = "", _statusFilter = "", _environmentFilter = "", _lifecycleFilter = "", _sort = "name";
    private string _editServiceUrl = "", _editDocumentationUrl = "", _editKnowledgebaseUrl = "", _editCodeRepoUrl = "";
    private string _vendorName = "", _vendorContactName = "", _vendorContactEmail = "", _vendorNotes = "";
    private string _editVendorName = "", _editVendorContactName = "", _editVendorContactEmail = "", _editVendorNotes = "";
    private string _editDependencyNotes = "", _editDependencyProtocol = "";
    private string _upstreamEncryption = "", _downstreamEncryption = "", _editEncryption = "";
    private string _presetCode = "", _presetName = "", _presetVersion = "", _optionCode = "", _optionName = "";
    private string _componentOptionGroup = "component_type", _componentOptionName = "";
    private string _newEnvironmentName = "", _newContact = "", _newDescription = "", _newServiceUrl = "", _newDocumentationUrl = "", _newCodeRepoUrl = "";
    private string _editEnvironmentName = "", _editContact = "";
    private Guid? _newComponentType, _newManagement, _newSolutionType, _newLifecycleOption, _newFit;
    private Guid? _editComponentType, _editManagement, _editSolutionType, _editLifecycleOption, _editFit;
    private Guid? _componentOptionId;
    private Guid? _hostTypeId, _hostedTypeId;
    private short? _componentOptionBehavior;
    private int _componentOptionSort;
    private int _componentOptionSelectionVersion;
    private bool _componentOptionActive = true;
    private Guid? _selectedPreset;
    private Guid? _newUpstreamProvider, _selectedProvider, _selectedConsumer;
    private Guid? _editDependencyProvider;
    private Guid? _selectedVendor;
    private Guid? _newOrg, _newGroup;
    private Guid? _accessGroup;
    private short _groupAccessLevel = 2;
    private short _newKind = 2, _newEnvironment = 1, _newCriticality = 1;
    private short _newUpstreamSeverity = 1, _newUpstreamRelationship = 1;
    private short _dependencySeverity = 1, _dependencyRelationship = 1;
    private short _downstreamSeverity = 1, _downstreamRelationship = 1;
    private short _editDependencySeverity, _editDependencyRelationship, _editDependencyDirection;
    private int _newSuggestionVersion, _upstreamSuggestionVersion, _downstreamSuggestionVersion;
    private int? _editDependencyPort;
    private short _editEnvironment, _editLifecycle, _editCriticality, _editVisibility;
    private bool _loading = true, _loadFailed, _signedIn, _busy, _isAdmin, _canApprove, _inventoryManager;
    private string SectionUrl(string section) => $"{Navigation.Uri.Split('#')[0]}#inventory-{section}";

    private async Task RevealAsync(string section)
    {
        try
        {
            await using var browser = await Js.InvokeAsync<IJSObjectReference>("import", "./browserUtils.js");
            await browser.InvokeVoidAsync("revealSection", $"inventory-{section}");
        }
        catch (JSException) { _error = "Could not expand the section. Select its heading to open it."; }
    }
    private IReadOnlyList<(string Label, string Value)> _savedProfile = [];
    private bool _upstreamContextUnavailable, _showHiddenCreate, _showHiddenEdit;
    private bool _addingUpstream, _addingDownstream;
    private int _page;
    private string _attention = "";
    private const int PageSize = 20;
    private long _loadVersion;
    private bool ReturnToHealthChecks => ReturnTo == "health-checks";
    private string CurrentPath => Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].TrimEnd('/');
    private bool IsAdministration => CurrentPath == "administration/inventory";
    private bool IsCreate => NodeId is null && (CurrentPath == "inventory/new" || UpstreamNodeId is not null);
    private bool IsList => NodeId is null && !IsCreate && !IsAdministration;
    private List<InventoryListItemResponse> FilteredNodes
    {
        get
        {
            var terms = _search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var filtered = _inventory.Where(node =>
                (_kindFilter == "" || node.NodeKind == _kindFilter) &&
                (_statusFilter == "" || HealthSummary.Health(node.EffectiveStatus) == _statusFilter ||
                    _statusFilter == "affected" && node.EffectiveStatus is "Outage" or "Degraded") &&
                (_environmentFilter == "" || node.Environment == _environmentFilter) &&
                (_attention == "" || _attention == "review" && node.NeedsApproval == true ||
                    _attention == "unassigned" && node.Owners is { Count: 0 }) &&
                (_lifecycleFilter == "" || node.LifecycleOptionId?.ToString() == _lifecycleFilter) &&
                terms.All(term => node.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    KindLabel(node.NodeKind).Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    node.OrgUnitName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true ||
                    node.Owners?.Any(owner => owner.Contains(term, StringComparison.OrdinalIgnoreCase)) == true));
            return _sort switch
            {
                "name-desc" => filtered.OrderByDescending(node => node.Name, StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Id).ToList(),
                "kind" => filtered.OrderBy(node => KindLabel(node.NodeKind), StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Name).ThenBy(node => node.Id).ToList(),
                "status" => filtered.OrderBy(node => PublicStatusPresentation.Describe(node.EffectiveStatus).Order).ThenBy(node => node.Name).ThenBy(node => node.Id).ToList(),
                _ => filtered.OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Id).ToList()
            };
        }
    }
    private void ResetPage() => _page = 0;
    private void ClearFilters()
    {
        _search = _kindFilter = _statusFilter = _environmentFilter = _lifecycleFilter = _attention = "";
        _sort = "name";
        ResetPage();
    }
    private void PreviousPage() { if (_page > 0) _page--; }
    private void NextPage() { if ((_page + 1) * PageSize < FilteredNodes.Count) _page++; }
    private void MarkDirty(string section) => _dirtySections.Add(section);
    private static bool IsTechnicalKind(short kind) => kind is 1 or 2 or 3;
    private static bool HasBusinessFit(short kind) => kind is 2 or 5 or 6;

    private IEnumerable<ComponentOptionResponse> ComponentOptions(string group, bool includeInactive = false) =>
        _taxonomy?.ComponentOptions.Where(option => option.Group == group && (includeInactive || option.IsActive)) ?? [];

    private IEnumerable<ComponentOptionResponse> AvailableComponentOptions(string group, Guid? selected) =>
        ComponentOptions(group, true).Where(option => option.IsActive || option.Id == selected);

    private short? ComponentOptionBehavior(Guid? id) =>
        _taxonomy?.ComponentOptions.FirstOrDefault(option => option.Id == id)?.Behavior;

    private void SetEditLifecycle()
    {
        if (ComponentOptionBehavior(_editLifecycleOption) is short behavior) _editLifecycle = behavior;
    }

    private void ResetComponentOption()
    {
        _componentOptionId = null;
        LoadComponentOption();
    }

    private async Task ChangeComponentOptionGroupAsync(ChangeEventArgs args)
    {
        if (_dirtySections.Contains("component-option") &&
            !await ConfirmAsync("Discard the unsaved component value changes?"))
        {
            _componentOptionSelectionVersion++;
            return;
        }
        _dirtySections.Remove("component-option");
        _componentOptionGroup = args.Value?.ToString() ?? "";
        ResetComponentOption();
    }

    private async Task ChangeComponentOptionAsync(ChangeEventArgs args)
    {
        if (_dirtySections.Contains("component-option") &&
            !await ConfirmAsync("Discard the unsaved component value changes?"))
        {
            _componentOptionSelectionVersion++;
            return;
        }
        _dirtySections.Remove("component-option");
        _componentOptionId = Guid.TryParse(args.Value?.ToString(), out var id) ? id : null;
        LoadComponentOption();
    }

    private void LoadComponentOption()
    {
        var option = ComponentOptions(_componentOptionGroup, true).FirstOrDefault(item => item.Id == _componentOptionId);
        _componentOptionName = option?.Name ?? "";
        _componentOptionBehavior = option?.Behavior;
        _componentOptionSort = option?.SortOrder ?? 0;
        _componentOptionActive = option?.IsActive ?? true;
    }

    private Task SaveComponentOptionAsync() => RunAsync(async () =>
    {
        var request = new SaveComponentOptionRequest(_componentOptionGroup, _componentOptionName,
            _componentOptionBehavior, _componentOptionSort, _componentOptionActive);
        if (_componentOptionId is Guid id)
        {
            if (!Check(await Api.UpdateComponentOptionAsync(id, request))) return;
        }
        else
        {
            var result = await Api.CreateComponentOptionAsync(request);
            if (!Check(result) || result.Value is null) return;
            _componentOptionId = result.Value.Id;
        }
        var taxonomy = await Api.GetTaxonomyAsync();
        if (!Check(taxonomy)) return;
        _taxonomy = taxonomy.Value;
        LoadComponentOption();
        _message = "Component value saved.";
    }, "component-option");

    private Task AddHostingRuleAsync() => RunAsync(async () =>
    {
        if (_hostTypeId is not Guid host || _hostedTypeId is not Guid hosted)
        { _error = "Select both component types."; return; }
        await SetHostingRuleAsync(new(host, hosted), true);
    }, "hosting-rule");

    private Task RemoveHostingRuleAsync(HostingTypeRuleResponse rule) => RunAsync(
        () => SetHostingRuleAsync(rule, false));

    private async Task SetHostingRuleAsync(HostingTypeRuleResponse rule, bool enabled)
    {
        if (!Check(await Api.SetHostingRuleAsync(rule, enabled))) return;
        var taxonomy = await Api.GetTaxonomyAsync();
        if (!Check(taxonomy)) return;
        _taxonomy = taxonomy.Value;
        _hostingCandidatesLoaded = false;
        _hostingCandidates.Clear();
        _selectedHostingCandidates.Clear();
        _message = enabled ? "Hosting rule added." : "Hosting rule removed.";
    }

    private string ComponentTypeName(Guid id) =>
        ComponentOptions("component_type", true).FirstOrDefault(option => option.Id == id)?.Name ?? "Unknown type";

    private Task LoadHostingCandidatesAsync() => RunAsync(async () =>
    {
        var response = await Api.GetHostingDefaultCandidatesAsync();
        if (!Check(response) || response.Value is null) return;
        _hostingCandidates = response.Value;
        _selectedHostingCandidates.Clear();
        _hostingCandidatesLoaded = true;
    });

    private void SelectAllHostingCandidates()
    {
        foreach (var candidate in _hostingCandidates) _selectedHostingCandidates.Add(candidate.Id);
    }

    private void SelectHostingCandidate(Guid id, ChangeEventArgs args)
    {
        if (args.Value is true) _selectedHostingCandidates.Add(id);
        else _selectedHostingCandidates.Remove(id);
    }

    private async Task ApplyHostingDefaultsAsync()
    {
        if (_busy || _selectedHostingCandidates.Count == 0 ||
            !await ConfirmAsync($"Convert {_selectedHostingCandidates.Count} selected approved dependencies to hosting?")) return;
        await RunAsync(async () =>
        {
            var selected = _hostingCandidates.Where(item => _selectedHostingCandidates.Contains(item.Id))
                .Select(item => new HostingDefaultSelection(item.Id, item.RowVersion)).ToArray();
            if (!Check(await Api.ApplyHostingDefaultsAsync(new(selected)))) return;
            _hostingCandidatesLoaded = false;
            _hostingCandidates.Clear();
            _selectedHostingCandidates.Clear();
            _message = $"Converted {selected.Length} dependencies to hosting.";
        });
    }

    private async Task ConfirmNavigationAsync(LocationChangingContext context)
    {
        if (_dirtySections.Count == 0) return;
        if (Navigation.ToAbsoluteUri(context.TargetLocation).GetLeftPart(UriPartial.Query) ==
            Navigation.ToAbsoluteUri(Navigation.Uri).GetLeftPart(UriPartial.Query)) return;
        if (await ConfirmAsync("You have unsaved changes. Leave this page and discard them?"))
            _dirtySections.Clear();
        else
            context.PreventNavigation();
    }

    protected override async Task OnParametersSetAsync()
    {
        var version = ++_loadVersion;
        _loading = true;
        _loadFailed = false;
        _error = null;
        _node = null;
        _nodes = [];
        _inventory = [];
        _options = null;
        _vendors = [];
        _taxonomy = null;
        _dependencies.Clear();
        _dependencySearch = "";
        _statusHistory.Clear();
        _groupAccessOptions.Clear();
        try
        {
            var session = await Sessions.GetSessionAsync();
            if (version != _loadVersion) return;
            _signedIn = session.IsSuccess;
            _isAdmin = session.Value?.Role == "SystemAdmin";
            _inventoryManager = session.Value?.Role is "SystemAdmin" or "ITAnalyst";
            _canApprove = _inventoryManager || session.Value?.Role == "GovernanceAdmin";
            if (!session.IsSuccess)
            {
                if (session.StatusCode != HttpStatusCode.Unauthorized)
                    _error = session.Detail ?? $"Unable to load session (HTTP {(int)session.StatusCode}).";
                return;
            }
            if (IsCreate && short.TryParse(CreateKind, out var kind) &&
                Kinds.Any(choice => choice.Value == kind && (_inventoryManager || kind <= 4)))
                _newKind = kind;
            if (IsList)
            {
                var inventory = await Api.ListInventoryAsync();
                if (version != _loadVersion || !Check(inventory)) return;
                _inventory = inventory.Value!;
                _nodes = _inventory.Select(node => new NodeReferenceResponse(node.Id, node.Name, node.NodeKind, node.EffectiveStatus)).ToList();
            }
            else
            {
                var nodes = await Api.ListAsync();
                if (version != _loadVersion || !Check(nodes)) return;
                _nodes = nodes.Value!;
            }
            if (NodeId is null && UpstreamNodeId is not null)
            {
                _newUpstreamProvider = Guid.TryParse(UpstreamNodeId, out var upstreamId) &&
                    UpstreamOptions(_newKind, null, true).Any(node => node.Id == upstreamId) ? upstreamId : null;
                _upstreamContextUnavailable = _newUpstreamProvider is null;
            }
            else
            {
                _upstreamContextUnavailable = false;
                if (NodeId is null) _newUpstreamProvider = null;
            }
            var options = await Api.GetOptionsAsync();
            if (version != _loadVersion || !Check(options)) return;
            _options = options.Value;
            var vendors = await Api.GetVendorsAsync();
            if (version != _loadVersion || !Check(vendors)) return;
            _vendors = vendors.Value!;
            var taxonomy = await Api.GetTaxonomyAsync();
            if (version != _loadVersion || !Check(taxonomy)) return;
            _taxonomy = taxonomy.Value;
            if (IsList && _page > 0)
                _page = Math.Min(_page, Math.Max(0, FilteredNodes.Count - 1) / PageSize);
            if (IsCreate)
            {
                var kinds = ComponentOptions("kind").Where(option => _inventoryManager || option.Behavior <= 4).ToArray();
                if (!kinds.Any(option => option.Behavior == _newKind) && kinds.FirstOrDefault()?.Behavior is short kindBehavior)
                    _newKind = kindBehavior;
                var environments = ComponentOptions("environment").ToArray();
                if (!environments.Any(option => option.Behavior == _newEnvironment) &&
                    environments.FirstOrDefault()?.Behavior is short environmentBehavior)
                    _newEnvironment = environmentBehavior;
                ValidateNewProvider();
            }
            if (NodeId is Guid id) await LoadNodeAsync(id, version);
        }
        catch (HttpRequestException) { if (version == _loadVersion) _error = "Unable to connect to the inventory server."; }
        catch (JsonException) { if (version == _loadVersion) _error = "The inventory server returned an unexpected response."; }
        finally
        {
            if (version == _loadVersion)
            {
                _loadFailed = _error is not null;
                _loading = false;
            }
        }
    }

    private async Task LoadNodeAsync(Guid id, long version)
    {
        _editingDependency = null;
        _addingUpstream = _addingDownstream = false;
        _upstreamEncryption = _downstreamEncryption = _editEncryption = "";
        var result = await Api.GetAsync(id);
        if (version != _loadVersion || !Check(result)) return;
        _node = result.Value;
        if (_node?.Details is not { } details) return;
        _selectedProvider = null;
        _selectedConsumer = null;
        _savedProfile = ProfileValues(details.Profile).ToArray();
        _profile = details.Profile ?? details.NodeKind switch
        {
            "UserApplication" => new(new ApplicationProfileData(), null, null),
            "AutomatedProcess" => new(null, new IntegrationProfileData(), null),
            "TechComponent" => new(null, null, new ComponentProfileData()),
            _ => null
        };
        _editName = details.Name;
        _editDisplay = details.PublicDisplayName ?? "";
        _editDescription = details.Description ?? "";
        _editServiceUrl = details.ServiceUrl ?? "";
        _editDocumentationUrl = details.DocumentationUrl ?? "";
        _editKnowledgebaseUrl = details.KnowledgebaseUrl ?? "";
        _editCodeRepoUrl = details.CodeRepoUrl ?? "";
        var metadata = details.ComponentMetadata;
        _editComponentType = metadata?.ComponentTypeId;
        _editManagement = metadata?.ManagementId;
        _editSolutionType = metadata?.SolutionTypeId;
        _editLifecycleOption = metadata?.LifecycleOptionId;
        _editFit = metadata?.FitId;
        _editEnvironmentName = metadata?.EnvironmentName ?? "";
        _editContact = metadata?.TechnicalContact ?? "";
        _editEnvironment = ValueFor(Environments, details.Environment);
        _editLifecycle = ValueFor(Lifecycles, details.LifecycleStage);
        _editCriticality = ValueFor(Criticalities, details.CriticalityTier);
        _editVisibility = ValueFor(Visibilities, details.VisibilityTier);
        _technicalOwners.Clear();
        _businessOwners.Clear();
        _selectedTags.Clear();
        _customValues.Clear();
        foreach (var field in CustomFields(details))
        {
            _customValues[field.Key] = details.CustomAttributes.ValueKind == JsonValueKind.Object &&
                details.CustomAttributes.TryGetProperty(field.Key, out var value) && value.ValueKind != JsonValueKind.Null
                ? value.ValueKind switch
                {
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.String => value.GetString() ?? "",
                    _ => value.GetRawText()
                } : "";
        }
        foreach (var tag in details.Tags.Where(tag => _taxonomy?.Options.Any(option => option.Id == tag.Id) == true))
            _selectedTags.Add(tag.Id);
        foreach (var owner in details.Owners)
            (owner.OwnerType == 1 ? _technicalOwners : _businessOwners).Add(owner.UserId);
        if (CanWrite(details))
        {
            var owners = await Api.GetOwnerOptionsAsync(id);
            if (version != _loadVersion || !Check(owners)) return;
            _ownerOptions = owners.Value!;
        }
        if (details.AccessLevel == "Owner")
        {
            var groupAccess = await Api.GetGroupAccessAsync(id);
            if (version != _loadVersion || !Check(groupAccess)) return;
            _groupAccessOptions = groupAccess.Value!;
        }
        var dependencies = await Api.GetDependenciesAsync(id);
        if (version != _loadVersion || !Check(dependencies)) return;
        _dependencies = dependencies.Value!;
        if (CanWrite(details))
        {
            var history = await Api.GetStatusHistoryAsync(id);
            if (version != _loadVersion || !Check(history)) return;
            _statusHistory = history.Value!;
        }
    }

    private static short ValueFor(Choice[] choices, string key) =>
        choices.FirstOrDefault(choice => choice.Key == key)?.Value
        ?? throw new JsonException($"Unknown inventory value: {key}");
    private static short LayerForKind(string kind) => kind switch
    {
        "TechComponent" => 1,
        "UserApplication" or "AutomatedProcess" or "ManualProcess" => 2,
        "BusinessService" or "BusinessCapability" => 3,
        _ => throw new JsonException($"Unknown inventory kind: {kind}")
    };
    private IEnumerable<NodeReferenceResponse> UpstreamOptions(short consumerKind, Guid? consumerId, bool hosting = false) =>
        _nodes.Where(node => node.Id != consumerId && (hosting || LayerForKind(node.NodeKind) <=
            LayerForKind(Kinds.Single(choice => choice.Value == consumerKind).Key)));
    private IEnumerable<NodeReferenceResponse> DownstreamOptions(string providerKind, Guid providerId, bool hosting = false) =>
        _nodes.Where(node => node.Id != providerId && (hosting || LayerForKind(node.NodeKind) >= LayerForKind(providerKind)));
    private void CancelNewSuggestion() => _newSuggestionVersion++;
    private void CancelUpstreamSuggestion() => _upstreamSuggestionVersion++;
    private void CancelDownstreamSuggestion() => _downstreamSuggestionVersion++;

    private async Task<short?> SuggestedRelationshipAsync(Guid? otherId, Guid? selectedType, bool otherIsHost)
    {
        if (otherId is not Guid id || selectedType is not Guid type) return 1;
        try
        {
            var response = await Api.GetAsync(id);
            if (!Check(response)) return null;
            var otherType = response.Value?.Details?.ComponentMetadata?.ComponentTypeId;
            return _taxonomy?.HostingTypeRules.Any(rule =>
                rule.HostTypeId == (otherIsHost ? otherType : type) &&
                rule.HostedTypeId == (otherIsHost ? type : otherType)) == true ? (short)2 : (short)1;
        }
        catch (HttpRequestException) { _error = "Unable to connect to the inventory server."; return null; }
        catch (JsonException) { _error = "The inventory server returned an unexpected response."; return null; }
    }

    private async Task SuggestNewHostingAsync()
    {
        _upstreamContextUnavailable = false;
        var version = ++_newSuggestionVersion;
        var suggestion = await SuggestedRelationshipAsync(_newUpstreamProvider, _newComponentType, true);
        if (version == _newSuggestionVersion && suggestion is short value) _newUpstreamRelationship = value;
    }

    private async Task SuggestUpstreamHostingAsync()
    {
        var version = ++_upstreamSuggestionVersion;
        var suggestion = await SuggestedRelationshipAsync(_selectedProvider, _node?.Details?.ComponentMetadata?.ComponentTypeId, true);
        if (version == _upstreamSuggestionVersion && suggestion is short value) _dependencyRelationship = value;
    }

    private async Task SuggestDownstreamHostingAsync()
    {
        var version = ++_downstreamSuggestionVersion;
        var suggestion = await SuggestedRelationshipAsync(_selectedConsumer, _node?.Details?.ComponentMetadata?.ComponentTypeId, false);
        if (version == _downstreamSuggestionVersion && suggestion is short value) _downstreamRelationship = value;
    }
    private static string ApprovalLabel(short status) => status switch
    {
        0 => "Proposed",
        1 => "Approved",
        2 => "Flagged for review",
        _ => "Unknown approval"
    };
    private static bool CanWrite(NodeDetailsResponse detail) => detail.AccessLevel is "Write" or "Owner";
    private string KindLabel(string kind)
    {
        var key = kind switch { "TechComponent" => "Component", "UserApplication" => "BusinessApplication", _ => kind };
        var value = Kinds.FirstOrDefault(choice => choice.Key == kind)?.Value;
        return _taxonomy?.Labels.FirstOrDefault(label => label.EntityKey == key)?.SingularLabel
            ?? ComponentOptions("kind", true).FirstOrDefault(option => option.Behavior == value)?.Name
            ?? Kinds.FirstOrDefault(choice => choice.Key == kind)?.Label ?? kind;
    }

    private string ComponentOptionLabel(Guid? id) =>
        _taxonomy?.ComponentOptions.FirstOrDefault(option => option.Id == id)?.Name ?? "Not specified";

    private static string? SafeExternalUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri.ToString() : null;

    private string EnvironmentLabel(string? environment)
    {
        if (environment is null) return "Not available";
        var value = Environments.FirstOrDefault(option => option.Key == environment)?.Value;
        return ComponentOptions("environment", true).FirstOrDefault(option => option.Behavior == value)?.Name ?? environment;
    }

    private string LifecycleLabel(Guid? id, string? lifecycle) =>
        id is null ? lifecycle ?? "Not available" : ComponentOptionLabel(id);

    private IEnumerable<CustomFieldResponse> CustomFields(NodeDetailsResponse detail) =>
        _taxonomy?.CustomFields.Where(field => field.TargetNodeKind == ValueFor(Kinds, detail.NodeKind)) ?? [];

    private static string CustomFieldValue(NodeDetailsResponse detail, string key) =>
        detail.CustomAttributes.ValueKind == JsonValueKind.Object &&
        detail.CustomAttributes.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.ToString() : "Not provided";

    private static bool HasCustomFieldValue(NodeDetailsResponse detail, string key) =>
        detail.CustomAttributes.ValueKind == JsonValueKind.Object &&
        detail.CustomAttributes.TryGetProperty(key, out var value) &&
        value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) &&
        (value.ValueKind != JsonValueKind.String || !string.IsNullOrWhiteSpace(value.GetString()));

    private IEnumerable<(string Label, string Value)> ProfileValues(NodeProfileResponse? profile)
    {
        var values = new List<(string, string)>();
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) values.Add((label, value));
        }
        if (profile?.Application is { } application)
        {
            if (application.VendorId is Guid vendorId)
                Add("Vendor", _vendors.FirstOrDefault(vendor => vendor.Id == vendorId)?.Name ?? "Unavailable");
            Add("Has support contract", application.HasSupportContract ? "Yes" : "No");
            Add("Deployment method", application.DeploymentMethod);
            Add("Target state", application.TargetState);
            Add("Assessment score", application.AssessmentScore?.ToString(CultureInfo.CurrentCulture));
            Add("Legacy application technical fit", application.TechnicalFit);
            Add("Standards status", application.StandardsStatus);
            Add("Legacy centrally managed flag", application.IsCentrallyManaged ? "Yes" : "No");
            if (application.WafEnabled is bool waf) Add("WAF enabled", waf ? "Yes" : "No");
            if (application.InternetFacing is bool internet) Add("Internet facing", internet ? "Yes" : "No");
            Add("Data residency", application.DataResidency);
            Add("RTO", application.Rto);
            Add("RPO", application.Rpo);
            Add("Ticket category or queue", application.TicketCategoryQueue);
            Add("Support tier", application.SupportTier);
            Add("Aliases", application.Aliases);
        }
        if (profile?.Integration is { } integration)
        {
            Add("Interface type", integration.InterfaceType);
            Add("Direction", integration.Direction);
            Add("Frequency", integration.Frequency);
            Add("Volume", integration.Volume);
            Add("Data format", integration.DataFormat);
            Add("Assessment score", integration.AssessmentScore?.ToString(CultureInfo.CurrentCulture));
            Add("SLA window", integration.SlaWindow);
        }
        if (profile?.Component is { } component)
        {
            if (component.TechnologySublayer is short sublayer)
                Add("Technology sublayer", sublayer switch { 1 => "Hosted service", 2 => "Compute / OS host", _ => sublayer.ToString() });
            Add("Hostname or FQDN", component.HostnameOrFqdn);
            Add("IP or subnet", component.IpOrSubnet);
            Add("OS platform", component.OsPlatform);
            Add("Hosting location", component.HostingLocation);
            Add("Patch window", component.PatchWindow);
            Add("Monitoring URL", component.MonitoringUrl);
        }
        return values;
    }

    private static IReadOnlyList<string> CustomFieldOptions(CustomFieldResponse field) =>
        field.OptionsJson is null ? [] : JsonSerializer.Deserialize<string[]>(field.OptionsJson) ?? [];

    private Task SaveCustomFieldsAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail) return;
        var values = new Dictionary<string, JsonElement>();
        foreach (var field in CustomFields(detail))
        {
            var raw = _customValues.GetValueOrDefault(field.Key, "");
            object? value = string.IsNullOrWhiteSpace(raw) ? null : raw;
            if (value is not null && field.DataType == 1)
            {
                if (!bool.TryParse(raw, out var boolean))
                { _error = $"Value '{raw}' is invalid for custom field '{field.Label}'."; return; }
                value = boolean;
            }
            if (value is not null && field.DataType == 5)
            {
                if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                { _error = $"Value '{raw}' is invalid for custom field '{field.Label}'."; return; }
                value = number;
            }
            values[field.Key] = JsonSerializer.SerializeToElement(value);
        }
        if (!Check(await Api.SaveCustomValuesAsync(detail.Id, new(detail.RowVersion, values)))) return;
        await RefreshAsync(detail.Id, "Custom fields saved.");
    }, "custom-fields", true);

    private static void SetOwner(HashSet<Guid> owners, Guid id, ChangeEventArgs args)
    {
        if (args.Value is true) owners.Add(id);
        else owners.Remove(id);
    }

    private Task SaveGroupAccessAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail) return;
        if (_accessGroup is not Guid groupId) { _error = "Select a group."; return; }
        var group = _groupAccessOptions.FirstOrDefault(item => item.Id == groupId);
        if (group is null) { _error = $"Group ID '{groupId}' is unavailable. Reload the component."; return; }
        if (!Check(await Api.SetGroupAccessAsync(detail.Id, groupId, _groupAccessLevel, group.AccessLevel))) return;
        await RefreshAsync(detail.Id, "Group access updated.");
    }, "group-access", true);

    private async Task RemoveGroupAccessAsync(NodeGroupAccessOption group)
    {
        if (_node?.Details is not { } detail || _busy ||
            !await ConfirmAsync($"Remove access for group {group.Name} ({group.Id})?")) return;
        await RunAsync(async () =>
        {
            if (!Check(await Api.SetGroupAccessAsync(detail.Id, group.Id, null, group.AccessLevel))) return;
            await RefreshAsync(detail.Id, "Group access removed.");
        }, reloadsDetails: true);
    }

    private static string AccessLabel(short? access) => access switch
    {
        1 => "Reference", 2 => "Read", 3 => "Write", 4 => "Owner", _ => "None"
    };

    private bool Check<T>(InventoryApiResponse<T> response)
    {
        if (response.IsSuccess) return true;
        if (response.StatusCode == HttpStatusCode.Unauthorized) _signedIn = false;
        _error = response.StatusCode == HttpStatusCode.Unauthorized
            ? "Your demo session has expired. Sign in again."
            : response.StatusCode == HttpStatusCode.Conflict
                ? $"{response.Detail ?? "This record changed."} Your edits remain here; review the current record in another tab before retrying."
            : response.Detail ?? $"Inventory request failed (HTTP {(int)response.StatusCode}).";
        return false;
    }

    private async Task RunAsync(Func<Task> action, string? savingSection = null, bool reloadsDetails = false)
    {
        if (_busy) return;
        if (reloadsDetails && _dirtySections.Any(section => section != savingSection) &&
            !await ConfirmAsync("This action reloads the record and discards unsaved changes in other sections. Continue?"))
            return;
        _busy = true;
        _error = _message = null;
        try
        {
            await action();
            if (_error is null && savingSection is not null) _dirtySections.Remove(savingSection);
        }
        catch (HttpRequestException) { _error = "Unable to connect to the inventory server."; }
        catch (JsonException) { _error = "The inventory server returned an unexpected response."; }
        finally { _busy = false; }
    }

    private Task CreateAsync() => RunAsync(async () =>
    {
        var org = _options?.OrgUnits.FirstOrDefault(org => org.Id == _newOrg);
        var group = _options?.Groups.FirstOrDefault(group => group.Id == _newGroup);
        if (org is null || (!_inventoryManager && group is null) || (group is not null && group.OrgUnitId != org.Id))
        { _error = "Select an authorized org unit and owning group."; return; }
        var response = await Api.CreateAsync(new(_newName, _newKind, org.Id, _newEnvironment,
            ComponentOptionBehavior(_newLifecycleOption) ?? 1, _newCriticality, group?.Id,
            _newUpstreamProvider, _newUpstreamSeverity, _newUpstreamRelationship,
            new(_newComponentType, _newManagement, _newSolutionType, _newLifecycleOption, _newFit, _newEnvironmentName, _newContact),
            _newDescription, _newServiceUrl, _newDocumentationUrl, _newCodeRepoUrl));
        if (Check(response) && response.Value is not null)
        {
            _dirtySections.Remove("create");
            Navigation.NavigateTo($"/inventory/{response.Value.Id}{(ReturnToHealthChecks ? "?returnTo=health-checks" : "")}");
        }
    }, "create");

    private void ClearNewGroup() => _newGroup = null;
    private void ValidateNewProvider()
    {
        if (_newUpstreamProvider is Guid id && !UpstreamOptions(_newKind, null, true).Any(node => node.Id == id))
        {
            _newUpstreamProvider = null;
            _upstreamContextUnavailable = true;
        }
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail) return;
        var owners = _technicalOwners.Select(id => new OwnerAssignment(id, 1))
            .Concat(_businessOwners.Select(id => new OwnerAssignment(id, 2))).ToList();
        var request = new UpdateNodeRequest(detail.RowVersion, _editName, _editEnvironment, _editLifecycle,
            _editCriticality, _editDisplay, _editDescription, _editServiceUrl, _editDocumentationUrl, _editKnowledgebaseUrl, _editCodeRepoUrl, owners,
            new(_editComponentType, _editManagement, _editSolutionType, _editLifecycleOption, _editFit, _editEnvironmentName, _editContact));
        if (!Check(await Api.UpdateAsync(detail.Id, request))) return;
        await RefreshAsync(detail.Id, "Node saved.");
    }, "edit", true);

    private async Task<bool> ConfirmAsync(string message)
    {
        try { return await Js.InvokeAsync<bool>("confirm", message); }
        catch (JSException) { _error = "Unable to open the confirmation. No changes were made."; return false; }
    }

    private Task ApproveNodeAsync(NodeDetailsResponse node) => RunAsync(async () =>
    {
        if (Check(await Api.ApproveNodeAsync(node.Id, node.RowVersion)))
            await RefreshAsync(node.Id, "Node approved.");
    }, reloadsDetails: true);

    private async Task DeleteNodeAsync(NodeDetailsResponse node)
    {
        if (_busy || !await ConfirmAsync($"Delete {node.Name} from inventory? The audit record will be retained.")) return;
        await RunAsync(async () =>
        {
            if (!Check(await Api.DeleteNodeAsync(node.Id, node.RowVersion))) return;
            _dirtySections.Clear();
            Navigation.NavigateTo("/inventory");
        }, reloadsDetails: true);
    }

    private async Task RetireAsync()
    {
        if (_node?.Details is not { } selected || _busy ||
            !await ConfirmAsync($"Retire {selected.Name}? Active dependencies may prevent retirement. History will be preserved.")) return;
        await RunAsync(async () =>
        {
            if (_node?.Details is not { } detail || !Check(await Api.RetireAsync(detail.Id, detail.RowVersion))) return;
            await RefreshAsync(detail.Id, "Node retired.");
        }, reloadsDetails: true);
    }

    private async Task SetVisibilityAsync()
    {
        if (_node?.Details is not { } selected || _busy ||
            !await ConfirmAsync($"Change visibility for {selected.Name}? This changes who may see the item.")) return;
        await RunAsync(async () =>
        {
            if (_node?.Details is not { } detail || !Check(await Api.SetVisibilityAsync(detail.Id, _editVisibility, detail.RowVersion))) return;
            await RefreshAsync(detail.Id, "Visibility updated.");
        }, "visibility", true);
    }

    private Task CreateDependencyAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || _selectedProvider is not Guid providerId)
        { _error = "Select an upstream provider."; return; }
        if (!Check(await Api.CreateDependencyAsync(detail.Id,
            new(providerId, _dependencySeverity, _dependencyRelationship, EncryptionRequirement: _upstreamEncryption)))) return;
        await RefreshAsync(detail.Id, "Dependency proposed for approval.");
    }, "dependency-create", true);

    private Task CreateDownstreamDependencyAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || _selectedConsumer is not Guid consumerId)
        { _error = "Select a downstream consumer."; return; }
        if (!Check(await Api.CreateDependencyAsync(consumerId,
            new(detail.Id, _downstreamSeverity, _downstreamRelationship, EncryptionRequirement: _downstreamEncryption)))) return;
        await RefreshAsync(detail.Id, "Dependency proposed for approval.");
    }, "downstream-create", true);

    private async Task CancelDependencyCreateAsync(bool upstream)
    {
        var section = upstream ? "dependency-create" : "downstream-create";
        if (_dirtySections.Contains(section) && !await ConfirmAsync("Discard the unsaved dependency changes?")) return;
        _dirtySections.Remove(section);
        if (upstream) { CancelUpstreamSuggestion(); _addingUpstream = false; _selectedProvider = null; _dependencyRelationship = 1; _upstreamEncryption = ""; }
        else { CancelDownstreamSuggestion(); _addingDownstream = false; _selectedConsumer = null; _downstreamRelationship = 1; _downstreamEncryption = ""; }
    }

    private async Task BeginEditDependency(DependencyResponse dependency)
    {
        if (_editingDependency?.Id != dependency.Id && _dirtySections.Contains("dependency-edit"))
        {
            if (!await ConfirmAsync("Discard the unsaved dependency changes?")) return;
            _dirtySections.Remove("dependency-edit");
        }
        if (dependency.RequestDirection is not short direction || dependency.RelationshipType is not short relationship)
        {
            _error = "Read access to both endpoints is required to edit this dependency.";
            return;
        }
        _editingDependency = dependency;
        _editDependencyProvider = dependency.ProviderNodeId;
        _editDependencySeverity = dependency.Severity;
        _editDependencyRelationship = relationship;
        _editDependencyDirection = direction;
        _editDependencyNotes = dependency.Notes ?? "";
        _editDependencyProtocol = dependency.NetworkProtocol ?? "";
        _editDependencyPort = dependency.NetworkPort;
        _editEncryption = dependency.EncryptionRequirement ?? "";
    }

    private async Task CancelEditDependency()
    {
        if (_dirtySections.Contains("dependency-edit") && !await ConfirmAsync("Discard the unsaved dependency changes?")) return;
        _dirtySections.Remove("dependency-edit");
        _editingDependency = null;
    }

    private Task SaveDependencyAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || _editingDependency is not { } dependency ||
            _editDependencyProvider is not Guid providerId)
        {
            _error = "Select an upstream provider.";
            return;
        }
        var notes = string.IsNullOrWhiteSpace(_editDependencyNotes) ? null : _editDependencyNotes.Trim();
        var networkProtocol = string.IsNullOrWhiteSpace(_editDependencyProtocol) ? null : _editDependencyProtocol.Trim();
        var changed = dependency.ProviderNodeId != providerId ||
            dependency.Severity != _editDependencySeverity ||
            dependency.RelationshipType != _editDependencyRelationship ||
            dependency.RequestDirection != _editDependencyDirection ||
            dependency.Notes != notes || dependency.NetworkProtocol != networkProtocol ||
            dependency.NetworkPort != _editDependencyPort || (dependency.EncryptionRequirement ?? "") != _editEncryption.Trim();
        var request = new UpdateDependencyRequest(dependency.RowVersion, providerId, _editDependencySeverity,
            _editDependencyRelationship, _editDependencyDirection, _editDependencyNotes, _editDependencyProtocol,
            _editDependencyPort, providerId != dependency.ProviderNodeId && string.IsNullOrWhiteSpace(_editEncryption)
                ? null : _editEncryption);
        if (!Check(await Api.UpdateDependencyAsync(detail.Id, dependency.Id, request))) return;
        _editingDependency = null;
        await RefreshAsync(detail.Id, changed
            ? "Dependency saved and returned to Proposed for reapproval."
            : "No dependency changes to save.");
    }, "dependency-edit", true);

    private Task ApproveDependencyAsync(DependencyResponse dependency) => RunAsync(async () =>
    {
        if (!Check(await Api.SetDependencyApprovalAsync(dependency.ConsumerNodeId, dependency.Id, 1))) return;
        await RefreshAsync(_node?.Details?.Id ?? dependency.ConsumerNodeId, "Dependency approved.");
    }, reloadsDetails: true);

    private async Task RemoveDependencyAsync(DependencyResponse dependency)
    {
        if (_busy || !await ConfirmAsync($"Remove the dependency between {dependency.ConsumerName} and {dependency.ProviderName}? It will no longer propagate status.")) return;
        await RunAsync(async () =>
        {
            if (!Check(await Api.RemoveDependencyAsync(dependency.ConsumerNodeId, dependency.Id))) return;
            await RefreshAsync(_node?.Details?.Id ?? dependency.ConsumerNodeId, "Dependency removed.");
        }, reloadsDetails: true);
    }

    private Task ClearLegacyStatusAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || !Check(await Api.ClearLegacyStatusAsync(detail.Id))) return;
        await RefreshAsync(detail.Id, "Legacy manual status cleared.");
    }, reloadsDetails: true);

    private Task SaveProfileAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || _profile is null ||
            !Check(await Api.UpdateProfileAsync(detail.Id, detail.RowVersion, _profile))) return;
        await RefreshAsync(detail.Id, "Profile saved.");
    }, "profile", true);

    private Task CreateVendorAsync() => RunAsync(async () =>
    {
        var result = await Api.CreateVendorAsync(new(_vendorName, _vendorContactName, _vendorContactEmail, _vendorNotes));
        if (!Check(result)) return;
        var vendors = await Api.GetVendorsAsync();
        if (!Check(vendors)) return;
        _vendors = vendors.Value!;
        _vendorName = _vendorContactName = _vendorContactEmail = _vendorNotes = "";
        _message = "Vendor created.";
    }, "vendor-create");

    private async Task LoadVendorAsync()
    {
        if (_dirtySections.Contains("vendor-edit"))
        {
            if (!await ConfirmAsync("Discard the unsaved vendor changes?"))
            {
                _selectedVendor = _vendorDetails?.Id;
                return;
            }
            _dirtySections.Remove("vendor-edit");
        }
        await RunAsync(async () =>
        {
            _vendorDetails = null;
            if (_selectedVendor is not Guid id) return;
            var result = await Api.GetVendorDetailsAsync(id);
            if (id != _selectedVendor || !Check(result) || result.Value is null) return;
            _vendorDetails = result.Value;
            _editVendorName = _vendorDetails.Name;
            _editVendorContactName = _vendorDetails.ContactName ?? "";
            _editVendorContactEmail = _vendorDetails.ContactEmail ?? "";
            _editVendorNotes = _vendorDetails.Notes ?? "";
        });
    }

    private Task SaveVendorAsync() => RunAsync(async () =>
    {
        if (_vendorDetails is not { } vendor) return;
        if (!Check(await Api.UpdateVendorAsync(vendor.Id, new(vendor.RowVersion, _editVendorName,
            _editVendorContactName, _editVendorContactEmail, _editVendorNotes)))) return;
        var vendors = await Api.GetVendorsAsync();
        if (!Check(vendors)) return;
        _vendors = vendors.Value!;
        var updated = await Api.GetVendorDetailsAsync(vendor.Id);
        if (!Check(updated)) return;
        _vendorDetails = updated.Value;
        _message = "Vendor saved.";
    }, "vendor-edit");

    private async Task RefreshTaxonomyAsync()
    {
        var taxonomy = await Api.GetTaxonomyAsync();
        if (Check(taxonomy)) _taxonomy = taxonomy.Value;
    }

    private Task CreatePresetAsync() => RunAsync(async () =>
    {
        var result = await Api.CreatePresetAsync(new(_presetCode, _presetName, _presetVersion));
        if (!Check(result)) return;
        _selectedPreset = result.Value!.Id;
        await RefreshTaxonomyAsync();
        _presetCode = _presetName = _presetVersion = "";
        if (_error is null) _message = "Taxonomy preset created.";
    }, "preset-create");

    private Task CreateOptionAsync() => RunAsync(async () =>
    {
        if (_selectedPreset is not Guid id) { _error = "Select a taxonomy preset."; return; }
        if (!Check(await Api.CreateOptionAsync(id, new(2, _optionCode, _optionName)))) return;
        await RefreshTaxonomyAsync();
        _optionCode = _optionName = "";
        if (_error is null) _message = "Framework option created.";
    }, "option-create");

    private Task ActivatePresetAsync() => RunAsync(async () =>
    {
        if (_selectedPreset is not Guid id) { _error = "Select a taxonomy preset."; return; }
        if (!Check(await Api.ActivatePresetAsync(id))) return;
        await RefreshTaxonomyAsync();
        if (_node?.Details is { } detail) await LoadNodeAsync(detail.Id, _loadVersion);
        if (_error is null) _message = "Taxonomy preset activated.";
    }, reloadsDetails: true);

    private Task SaveTagsAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail ||
            !Check(await Api.SetTagsAsync(detail.Id, detail.RowVersion, _selectedTags.ToArray()))) return;
        await RefreshAsync(detail.Id, "Framework tags saved.");
    }, "tags", true);

    private async Task RefreshAsync(Guid id, string message)
    {
        var list = await Api.ListAsync();
        if (!Check(list)) return;
        _nodes = list.Value!;
        await LoadNodeAsync(id, _loadVersion);
        if (_error is null)
        {
            _dirtySections.Clear();
            _message = message;
        }
    }
}
