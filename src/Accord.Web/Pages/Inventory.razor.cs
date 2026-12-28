using System.Net;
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
    private List<NodeReferenceResponse> _nodes = [];
    private List<InventoryListItemResponse> _inventory = [];
    private List<DependencyResponse> _dependencies = [];
    private List<NodeStatusHistoryEntry> _statusHistory = [];
    private List<InventoryUserOption> _ownerOptions = [];
    private List<VendorOption> _vendors = [];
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
    private string _presetCode = "", _presetName = "", _presetVersion = "", _optionCode = "", _optionName = "";
    private Guid? _selectedPreset;
    private Guid? _newUpstreamProvider, _selectedProvider;
    private Guid? _editDependencyProvider;
    private Guid? _selectedVendor;
    private Guid? _newOrg, _newGroup;
    private short _newKind = 2, _newEnvironment = 1, _newCriticality = 1;
    private short _newUpstreamSeverity = 1, _newUpstreamRelationship = 1;
    private short _dependencySeverity = 1, _dependencyRelationship = 1, _manualStatus;
    private short _editDependencySeverity, _editDependencyRelationship, _editDependencyDirection;
    private int? _editDependencyPort;
    private short _editEnvironment, _editLifecycle, _editCriticality, _editVisibility;
    private bool _loading = true, _loadFailed, _signedIn, _busy, _isAdmin, _canApprove;
    private bool _upstreamContextUnavailable;
    private int _page;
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
            var search = _search.Trim();
            var filtered = _inventory.Where(node =>
                (node.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                 KindLabel(node.NodeKind).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                 (node.Organization?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                 (node.Owners?.Any(owner => owner.Contains(search, StringComparison.OrdinalIgnoreCase)) ?? false)) &&
                (_kindFilter == "" || node.NodeKind == _kindFilter) &&
                (_statusFilter == "" || node.EffectiveStatus == _statusFilter) &&
                (_environmentFilter == "" || node.Environment == _environmentFilter) &&
                (_lifecycleFilter == "" || node.LifecycleStage == _lifecycleFilter));
            return _sort switch
            {
                "name-desc" => filtered.OrderByDescending(node => node.Name, StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Id).ToList(),
                "kind" => filtered.OrderBy(node => KindLabel(node.NodeKind), StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Name).ThenBy(node => node.Id).ToList(),
                "status" => filtered.OrderBy(node => AccordStatus.LabelForStatus(node.EffectiveStatus), StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Name).ThenBy(node => node.Id).ToList(),
                _ => filtered.OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase).ThenBy(node => node.Id).ToList()
            };
        }
    }
    private void ResetPage() => _page = 0;
    private void ClearFilters()
    {
        _search = _kindFilter = _statusFilter = _environmentFilter = _lifecycleFilter = "";
        _sort = "name";
        ResetPage();
    }
    private void PreviousPage() { if (_page > 0) _page--; }
    private void NextPage() { if ((_page + 1) * PageSize < FilteredNodes.Count) _page++; }
    private void MarkDirty(string section) => _dirtySections.Add(section);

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
        _statusHistory.Clear();
        try
        {
            var session = await Sessions.GetSessionAsync();
            if (version != _loadVersion) return;
            _signedIn = session.IsSuccess;
            _isAdmin = session.Value?.Role == "SystemAdmin";
            _canApprove = session.Value?.Role is "SystemAdmin" or "GovernanceAdmin";
            if (!session.IsSuccess)
            {
                if (session.StatusCode != HttpStatusCode.Unauthorized)
                    _error = session.Detail ?? $"Unable to load session (HTTP {(int)session.StatusCode}).";
                return;
            }
            if (IsCreate && short.TryParse(CreateKind, out var kind) &&
                Kinds.Any(choice => choice.Value == kind && (_isAdmin || kind <= 4)))
                _newKind = kind;
            if (IsList)
            {
                var inventory = await Api.ListInventoryAsync();
                if (version != _loadVersion || !Check(inventory)) return;
                _inventory = inventory.Value!;
                _nodes = _inventory.Select(node => new NodeReferenceResponse(node.Id, node.Name, node.NodeKind, node.EffectiveStatus)).ToList();
                ResetPage();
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
                    UpstreamOptions(_newKind, null).Any(node => node.Id == upstreamId) ? upstreamId : null;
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
        var result = await Api.GetAsync(id);
        if (version != _loadVersion || !Check(result)) return;
        _node = result.Value;
        if (_node?.Details is not { } details) return;
        _selectedProvider = null;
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
        _editEnvironment = ValueFor(Environments, details.Environment);
        _editLifecycle = ValueFor(Lifecycles, details.LifecycleStage);
        _editCriticality = ValueFor(Criticalities, details.CriticalityTier);
        _editVisibility = ValueFor(Visibilities, details.VisibilityTier);
        _manualStatus = ValueFor(
            [new(0, "Healthy", "Healthy"), new(1, "Degraded", "Degraded"), new(2, "Outage", "Outage")],
            details.DirectStatus ?? "Healthy");
        _technicalOwners.Clear();
        _businessOwners.Clear();
        _selectedTags.Clear();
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
    private IEnumerable<NodeReferenceResponse> UpstreamOptions(short consumerKind, Guid? consumerId) =>
        _nodes.Where(node => node.Id != consumerId && LayerForKind(node.NodeKind) <=
            LayerForKind(Kinds.Single(choice => choice.Value == consumerKind).Key));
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
        return _taxonomy?.Labels.FirstOrDefault(label => label.EntityKey == key)?.SingularLabel
            ?? Kinds.FirstOrDefault(choice => choice.Key == kind)?.Label ?? kind;
    }

    private IEnumerable<CustomFieldResponse> CustomFields(NodeDetailsResponse detail) =>
        _taxonomy?.CustomFields.Where(field => field.TargetNodeKind == ValueFor(Kinds, detail.NodeKind)) ?? [];

    private static string CustomFieldValue(NodeDetailsResponse detail, string key) =>
        detail.CustomAttributes.ValueKind == JsonValueKind.Object &&
        detail.CustomAttributes.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.ToString() : "Not provided";

    private static void SetOwner(HashSet<Guid> owners, Guid id, ChangeEventArgs args)
    {
        if (args.Value is true) owners.Add(id);
        else owners.Remove(id);
    }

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
        if (org is null || (!_isAdmin && group is null) || (group is not null && group.OrgUnitId != org.Id))
        { _error = "Select an authorized organization and owning group."; return; }
        var response = await Api.CreateAsync(new(_newName, _newKind, org.Id, _newEnvironment, 1, _newCriticality, group?.Id,
            _newUpstreamProvider, _newUpstreamSeverity, _newUpstreamRelationship));
        if (Check(response) && response.Value is not null)
        {
            _dirtySections.Remove("create");
            Navigation.NavigateTo($"/inventory/{response.Value.Id}{(ReturnToHealthChecks ? "?returnTo=health-checks" : "")}");
        }
    }, "create");

    private void ClearNewGroup() => _newGroup = null;
    private void ClearProviderWarning() => _upstreamContextUnavailable = false;
    private void ValidateNewProvider()
    {
        if (_newUpstreamProvider is Guid id && !UpstreamOptions(_newKind, null).Any(node => node.Id == id))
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
            _editCriticality, _editDisplay, _editDescription, _editServiceUrl, _editDocumentationUrl, _editKnowledgebaseUrl, _editCodeRepoUrl, owners);
        if (!Check(await Api.UpdateAsync(detail.Id, request))) return;
        await RefreshAsync(detail.Id, "Node saved.");
    }, "edit", true);

    private async Task<bool> ConfirmAsync(string message)
    {
        try { return await Js.InvokeAsync<bool>("confirm", message); }
        catch (JSException) { _error = "Unable to open the confirmation. No changes were made."; return false; }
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
            new(providerId, _dependencySeverity, _dependencyRelationship)))) return;
        await RefreshAsync(detail.Id, "Dependency proposed for approval.");
    }, "dependency-create", true);

    private async Task BeginEditDependency(DependencyResponse dependency)
    {
        if (_editingDependency?.Id != dependency.Id && _dirtySections.Contains("dependency-edit"))
        {
            if (!await ConfirmAsync("Discard the unsaved dependency changes?")) return;
            _dirtySections.Remove("dependency-edit");
        }
        if (dependency.RequestDirection is not short direction)
        {
            _error = "Read access to both endpoints is required to edit this dependency.";
            return;
        }
        _editingDependency = dependency;
        _editDependencyProvider = dependency.ProviderNodeId;
        _editDependencySeverity = dependency.Severity;
        _editDependencyRelationship = dependency.RelationshipType;
        _editDependencyDirection = direction;
        _editDependencyNotes = dependency.Notes ?? "";
        _editDependencyProtocol = dependency.NetworkProtocol ?? "";
        _editDependencyPort = dependency.NetworkPort;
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
            dependency.NetworkPort != _editDependencyPort;
        var request = new UpdateDependencyRequest(dependency.RowVersion, providerId, _editDependencySeverity,
            _editDependencyRelationship, _editDependencyDirection, _editDependencyNotes, _editDependencyProtocol,
            _editDependencyPort);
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

    private Task SetManualStatusAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || !Check(await Api.SetStatusAsync(detail.Id, _manualStatus))) return;
        await RefreshAsync(detail.Id, "Manual status updated.");
    }, "status", true);

    private Task ClearManualStatusAsync() => RunAsync(async () =>
    {
        if (_node?.Details is not { } detail || !Check(await Api.SetStatusAsync(detail.Id, null))) return;
        await RefreshAsync(detail.Id, "Manual status cleared.");
    }, "status", true);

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
