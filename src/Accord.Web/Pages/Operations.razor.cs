using System.Collections.Concurrent;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Accord.Shared.Inventory;
using Accord.Web.Components;
using Accord.Web.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Accord.Web.Pages;

public partial class Operations
{
    [Inject] private InventoryApiService Api { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [CascadingParameter] private Accord.Shared.DemoSession? Session { get; set; }

    private string View => Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].TrimEnd('/').ToLowerInvariant();
    private string Title => View switch
    {
        "operations" => "My dashboard",
        "operations/notifications" => "Incident notifications",
        "operations/flow" => "Layered flow and graph",
        _ => "Service-desk triage"
    };
    private int _servicePage;
    private const int ServicesPerPage = 20;

    private List<OperationalNodeResponse> _services = [];
    private List<NodeReferenceResponse> _ownedServices = [];
    private List<OutageResponse> _outages = [];
    private List<OutageHealthCheckRequestResponse> _healthChecks = [];
    private List<DependencyResponse> _dependencies = [];
    private List<VendorOption> _vendors = [];
    private readonly Dictionary<Guid, OutageMuteStateResponse> _muteStates = [];
    private readonly Dictionary<Guid, string> _muteErrors = [];
    private readonly HashSet<Guid> _muteLoading = [];
    private readonly HashSet<Guid> _muteBusy = [];
    private readonly Dictionary<Guid, List<OutageHealthCheckRequestResponse>> _incidentResponses = [];
    private readonly Dictionary<Guid, string> _incidentResponseErrors = [];
    private readonly HashSet<Guid> _incidentResponseLoading = [];
    private readonly HashSet<string> _expandedGraphLayers = [];
    private Guid? _hoveredGraphNode;
    private const int GraphLaneLimit = 6;
    private int _flowZoom = 100;
    private bool _fitFlow;
    private string _flowSearch = "", _flowHealth = "";
    private string _graphLens = "dependency";
    private OperationalNodeResponse? _selectedService;
    private NodeDetailsResponse? _selectedDetails;
    private string _search = "";
    private bool _missingContact;
    private string? _error;
    private string? _detailError;
    private string? _graphError;
    private string? _serviceExportError;
    private string? _impactExportError;
    private DateTimeOffset? _lastUpdated;
    private bool _loading;
    private bool _detailLoading;
    private bool _graphLoading;
    private bool _includeOwnerContacts;
    private bool _hidden;
    private bool _disposed;
    private bool _focusServiceDetails;
    private ElementReference _serviceDetailsHeading;
    private long _selectionVersion;
    private CancellationTokenSource _pollingCancellation = new();
    private Task? _pollingTask;
    private Task? _visibilityInitialization;
    private IJSObjectReference? _browserModule;
    private IJSObjectReference? _visibilitySubscription;
    private IJSObjectReference? _operationsModule;
    private DotNetObjectReference<Operations>? _visibilityCallback;

    private IEnumerable<OperationalNodeResponse> FilteredServices =>
        FindServices(_search).Where(service => !_missingContact || service.Owners is { } owners &&
            !owners.Any(owner => ValidEmail(owner.Email) is not null));

    private IEnumerable<OperationalNodeResponse> FindServices(string query)
    {
        var search = query.Trim();
        return _services.Where(service =>
                service.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                service.NodeKind.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                StatusText(service.EffectiveStatus).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                AccordStatus.LabelForStatus(service.EffectiveStatus).Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (service.Aliases?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(service => PublicStatusPresentation.Describe(service.EffectiveStatus).Order)
            .ThenBy(service => service.Name);
    }

    private IEnumerable<OperationalNodeResponse> FlowChoices => FindServices(_flowSearch)
        .Where(service => _flowHealth == "" || service.EffectiveStatus == _flowHealth);

    private void ClearFlowFilters() => _flowHealth = _flowSearch = "";

    private List<OutageResponse> CurrentMaintenance => _outages
        .Where(outage => outage.Type == "Planned" && (outage.Status is "Active" or "Scheduled"))
        .OrderBy(outage => outage.StartsAt).ToList();

    private IEnumerable<(OutageResponse Incident, OutageUpdateResponse? Latest)> ActiveIncidents => _outages
        .Where(item => item.Status == "Active" && item.Type == "Unplanned")
        .Select(item => (Incident: item, Latest: item.Updates.MaxBy(update => update.CreatedAt)))
        .OrderByDescending(item => item.Latest?.CreatedAt ?? item.Incident.StartsAt);

    private string? PrimaryOwnerEmail => _selectedService?.Owners?
        .Select(owner => ValidEmail(owner.Email)).FirstOrDefault(email => email is not null);

    protected override async Task OnInitializedAsync() => await RefreshAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusServiceDetails && _selectedService is not null && View is "triage" or "service-desk")
        {
            _focusServiceDetails = false;
            await _serviceDetailsHeading.FocusAsync();
        }
        if (firstRender)
        {
            _visibilityInitialization = InitializeVisibilityAsync();
            await _visibilityInitialization;
        }
    }

    private async Task InitializeVisibilityAsync()
    {
        _browserModule = await JS.InvokeAsync<IJSObjectReference>("import", "./browserUtils.js");
        if (_disposed) return;
        _visibilityCallback = DotNetObjectReference.Create(this);
        _visibilitySubscription = await _browserModule.InvokeAsync<IJSObjectReference>(
            "observeVisibility", _visibilityCallback);
        if (_disposed) return;
        _hidden = await _visibilitySubscription.InvokeAsync<bool>("isHidden");
        if (!_disposed) _pollingTask = PollAsync(_pollingCancellation.Token);
    }

    [JSInvokable]
    public async Task OnVisibilityChanged(bool isHidden)
    {
        if (_disposed) return;
        _hidden = isHidden;
        if (!_hidden)
        {
            await RefreshAsync();
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await InvokeAsync(async () =>
                {
                    if (!_hidden && !_disposed)
                    {
                        await RefreshAsync();
                        StateHasChanged();
                    }
                });
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task RefreshAsync()
    {
        if (_loading) return;
        _loading = true;
        _error = null;
        try
        {
            var servicesTask = Api.ListOperationalAsync();
            var ownedTask = Api.ListOwnedAsync();
            var outagesTask = Api.GetOutagesAsync();
            var checksTask = Api.GetMyHealthChecksAsync();
            var vendorsTask = Api.GetVendorsAsync();
            await Task.WhenAll(servicesTask, ownedTask, outagesTask, checksTask, vendorsTask);

            var errors = new List<string>();
            if (servicesTask.Result.IsSuccess && servicesTask.Result.Value is not null)
            {
                _services = servicesTask.Result.Value;
                if (_selectedService is not null)
                {
                    _selectedService = _services.FirstOrDefault(service => service.Id == _selectedService.Id);
                    if (_selectedService is null || _selectedService.DirectStatus is null)
                        ClearSelectedDetails();
                }
            }
            else if (servicesTask.Result.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                _services = [];
                _ownedServices = [];
                _outages = [];
                _healthChecks = [];
                _vendors = [];
                _muteStates.Clear();
                _muteErrors.Clear();
                _incidentResponses.Clear();
                _incidentResponseErrors.Clear();
                _selectedService = null;
                ClearSelectedDetails();
                _lastUpdated = null;
                _error = servicesTask.Result.Detail ?? "Your session cannot access operational data.";
                return;
            }
            else errors.Add($"Inventory: {servicesTask.Result.Detail ?? "unable to load visible services"}");
            if (ownedTask.Result.IsSuccess && ownedTask.Result.Value is not null)
                _ownedServices = ownedTask.Result.Value;
            else errors.Add($"My services: {ownedTask.Result.Detail ?? "unable to load owned services"}");

            if (outagesTask.Result.IsSuccess && outagesTask.Result.Value is not null)
            {
                _outages = outagesTask.Result.Value;
                var relevant = _selectedService is null ? [] : RelatedIncidents(_selectedService.Id).Select(item => item.Id).ToHashSet();
                foreach (var id in _incidentResponses.Keys.Where(id => !relevant.Contains(id)).ToArray())
                    _incidentResponses.Remove(id);
                foreach (var id in _incidentResponseErrors.Keys.Where(id => !relevant.Contains(id)).ToArray())
                    _incidentResponseErrors.Remove(id);
                var responseIds = _incidentResponses.Keys.ToArray();
                await Task.WhenAll(responseIds.Select(LoadIncidentResponsesAsync));
            }
            else if (outagesTask.Result.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                _outages = [];
                _incidentResponses.Clear();
                _incidentResponseErrors.Clear();
                errors.Add($"Outages: {outagesTask.Result.Detail ?? "access is no longer available"}");
            }
            else errors.Add($"Outages: {outagesTask.Result.Detail ?? "unable to load outage data"}");

            if (checksTask.Result.IsSuccess && checksTask.Result.Value is not null)
                _healthChecks = checksTask.Result.Value;
            else errors.Add($"Health checks: {checksTask.Result.Detail ?? "unable to load owner health checks"}");

            if (vendorsTask.Result.IsSuccess && vendorsTask.Result.Value is not null)
                _vendors = vendorsTask.Result.Value;
            else errors.Add($"Vendors: {vendorsTask.Result.Detail ?? "unable to load vendor names"}");

            _error = errors.Count == 0 ? null : string.Join(" ", errors);
            if (errors.Count == 0) _lastUpdated = DateTimeOffset.UtcNow;
        }
        catch (HttpRequestException)
        {
            _error = "Unable to connect to the Accord API. Previously loaded data is retained.";
        }
        catch (JsonException)
        {
            _error = "The Accord API returned an unexpected response. Previously loaded data is retained.";
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task SelectServiceAsync(Guid id)
    {
        _expandedGraphLayers.Clear();
        if (View == "operations/flow") ClearFlowFilters();
        _selectedService = _services.FirstOrDefault(service => service.Id == id);
        await LoadSelectedServiceAsync();
    }

    private Task SelectServiceFromListAsync(Guid id)
    {
        _focusServiceDetails = true;
        return SelectServiceAsync(id);
    }

    private async Task OnGraphSelectionChangedAsync(ChangeEventArgs args)
    {
        if (Guid.TryParse(args.Value?.ToString(), out var id))
            await SelectServiceAsync(id);
        else if (string.IsNullOrWhiteSpace(args.Value?.ToString()))
        {
            _selectedService = null;
            await LoadSelectedServiceAsync();
        }
    }

    private async Task LoadSelectedServiceAsync()
    {
        var selected = _selectedService;
        _hoveredGraphNode = null;
        _incidentResponses.Clear();
        _incidentResponseErrors.Clear();
        var version = ++_selectionVersion;
        _selectedDetails = null;
        _dependencies = [];
        _detailError = null;
        _graphError = null;
        _detailLoading = false;
        _graphLoading = false;
        if (selected is null || selected.DirectStatus is null) return;
        _detailLoading = true;
        _graphLoading = true;
        try
        {
            var detailsTask = Api.GetAsync(selected.Id);
            var dependenciesTask = Api.GetDependenciesAsync(selected.Id);
            await Task.WhenAll(detailsTask, dependenciesTask);
            if (_disposed || version != _selectionVersion) return;

            var details = detailsTask.Result;
            if (!details.IsSuccess)
                _detailError = details.Detail ?? "Unable to load service support details.";
            else
                _selectedDetails = details.Value?.Details;

            var dependencies = dependenciesTask.Result;
            if (!dependencies.IsSuccess || dependencies.Value is null)
                _graphError = dependencies.Detail ?? "Unable to load visible dependency data.";
            else
                _dependencies = dependencies.Value;
        }
        catch (HttpRequestException)
        {
            if (version == _selectionVersion)
            {
                _detailError = "Unable to connect to the Accord API.";
                _graphError = _detailError;
            }
        }
        catch (JsonException)
        {
            if (version == _selectionVersion)
            {
                _detailError = "The Accord API returned an unexpected response.";
                _graphError = _detailError;
            }
        }
        finally
        {
            if (version == _selectionVersion)
            {
                _detailLoading = false;
                _graphLoading = false;
            }
        }
    }

    private void ClearSelectedDetails()
    {
        _selectionVersion++;
        _selectedDetails = null;
        _dependencies = [];
        _expandedGraphLayers.Clear();
        _hoveredGraphNode = null;
        _incidentResponses.Clear();
        _incidentResponseErrors.Clear();
        _detailError = null;
        _graphError = null;
        _detailLoading = false;
        _graphLoading = false;
    }

    private List<OutageResponse> RelatedIncidents(Guid serviceId) =>
        _outages.Where(outage => (outage.Status is "Active" or "Scheduled") &&
            outage.AffectedNodes.Any(node => node.Id == serviceId))
            .OrderBy(outage => outage.StartsAt).ToList();

    private async Task LoadIncidentResponsesAsync(Guid outageId)
    {
        if (!_incidentResponseLoading.Add(outageId)) return;
        var version = _selectionVersion;
        _incidentResponseErrors.Remove(outageId);
        try
        {
            var response = await Api.GetHealthChecksAsync(outageId);
            if (_disposed || version != _selectionVersion || _selectedService is null ||
                RelatedIncidents(_selectedService.Id).All(outage => outage.Id != outageId)) return;
            if (response.IsSuccess && response.Value is not null)
                _incidentResponses[outageId] = response.Value;
            else
            {
                if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.NotFound)
                    _incidentResponses.Remove(outageId);
                _incidentResponseErrors[outageId] = response.Detail ?? "Health-check responses are unavailable or could not be loaded.";
            }
        }
        catch (HttpRequestException)
        {
            if (version == _selectionVersion) _incidentResponseErrors[outageId] = "Unable to connect to the Accord API.";
        }
        catch (JsonException)
        {
            if (version == _selectionVersion) _incidentResponseErrors[outageId] = "The Accord API returned an unexpected health-check response.";
        }
        finally { _incidentResponseLoading.Remove(outageId); }
    }

    private async Task LoadOutageMuteAsync(Guid outageId)
    {
        if (!_muteLoading.Add(outageId)) return;
        _muteErrors.Remove(outageId);
        try
        {
            var response = await Api.GetOutageMuteAsync(outageId);
            if (!response.IsSuccess || response.Value is null)
                _muteErrors[outageId] = response.Detail ?? "Unable to load outage notification settings.";
            else
                _muteStates[outageId] = response.Value;
        }
        catch (HttpRequestException)
        {
            _muteErrors[outageId] = "Unable to connect to the Accord API.";
        }
        catch (JsonException)
        {
            _muteErrors[outageId] = "The Accord API returned an unexpected notification response.";
        }
        finally
        {
            _muteLoading.Remove(outageId);
        }
    }

    private async Task ToggleOutageMuteAsync(Guid outageId)
    {
        if (!_muteStates.TryGetValue(outageId, out var state) || !_muteBusy.Add(outageId)) return;
        _muteErrors.Remove(outageId);
        var changed = false;
        try
        {
            if (state.IsMuted)
            {
                var response = await Api.UnmuteOutageAsync(outageId);
                if (!response.IsSuccess)
                    _muteErrors[outageId] = response.Detail ?? "Unable to update outage notification settings.";
                else changed = true;
            }
            else
            {
                var response = await Api.MuteOutageAsync(outageId);
                if (!response.IsSuccess)
                    _muteErrors[outageId] = response.Detail ?? "Unable to update outage notification settings.";
                else changed = true;
            }
        }
        catch (HttpRequestException)
        {
            _muteErrors[outageId] = "Unable to connect to the Accord API.";
        }
        catch (JsonException)
        {
            _muteErrors[outageId] = "The Accord API returned an unexpected notification response.";
        }
        finally
        {
            _muteBusy.Remove(outageId);
        }
        if (changed) await LoadOutageMuteAsync(outageId);
    }

    private IEnumerable<KeyValuePair<string, List<GraphNode>>> GraphLayers()
    {
        var nodes = _dependencies.SelectMany(edge => new[]
            {
                (Id: edge.ProviderNodeId, Name: edge.ProviderName, Kind: edge.ProviderKind),
                (Id: edge.ConsumerNodeId, Name: edge.ConsumerName, Kind: edge.ConsumerKind)
            })
            .DistinctBy(node => node.Id)
            .Select(node =>
            {
                var reference = _services.FirstOrDefault(service => service.Id == node.Id);
                return reference is null
                    ? new GraphNode(node.Id, node.Name, node.Kind, null, null, null)
                    : new GraphNode(reference.Id, reference.Name, reference.NodeKind, reference.EffectiveStatus,
                        reference.TechnologySublayer, reference.CriticalityTier);
            })
            .ToList();
        if (_selectedService is not null && nodes.All(node => node.Id != _selectedService.Id))
            nodes.Add(new GraphNode(_selectedService.Id, _selectedService.Name, _selectedService.NodeKind,
                _selectedService.EffectiveStatus, _selectedService.TechnologySublayer, _selectedService.CriticalityTier));
        var groups = nodes.GroupBy(LayerName).ToDictionary(group => group.Key, group => group.ToList());
        var lanes = new[] { "Business capabilities", "Business services", "Applications",
            "Processes and integrations", "Hosted services", "Compute / OS hosts" };
        return lanes.Concat(groups.Keys.Except(lanes).OrderBy(LayerOrder))
            .Select(lane => new KeyValuePair<string, List<GraphNode>>(
                lane, groups.GetValueOrDefault(lane, [])
                    .OrderByDescending(node => node.Id == _selectedService?.Id)
                    .ThenBy(node => node.EffectiveStatus is "Outage" or "Degraded" || node.CriticalityTier == 1 ? 0 : 1)
                    .ThenBy(node => node.Name).ToList()));
    }

    private IEnumerable<GraphNode> VisibleLayerNodes(KeyValuePair<string, List<GraphNode>> layer) =>
        _expandedGraphLayers.Contains(layer.Key) ? layer.Value : layer.Value.Take(GraphLaneLimit);

    private void ToggleGraphLayer(string layer)
    {
        if (!_expandedGraphLayers.Add(layer)) _expandedGraphLayers.Remove(layer);
    }

    private (List<GraphVisualNode> Nodes, List<GraphVisualLane> Lanes, int Height) GraphLayout()
    {
        var nodes = new List<GraphVisualNode>();
        var lanes = new List<GraphVisualLane>();
        var top = 10;
        foreach (var layer in GraphLayers())
        {
            var visible = VisibleLayerNodes(layer).ToList();
            var height = 45 + ((visible.Count + 2) / 3) * 80;
            lanes.Add(new GraphVisualLane(layer.Key, top, height));
            nodes.AddRange(visible.Select((node, index) =>
                new GraphVisualNode(node, 35 + (index % 3) * 260, top + 38 + (index / 3) * 80)));
            top += height + 12;
        }
        return (nodes, lanes, Math.Max(180, top));
    }

    private int GraphVisualHeight => GraphLayout().Height;
    private List<GraphVisualNode> GraphVisualNodes() => GraphLayout().Nodes;
    private List<GraphVisualLane> GraphVisualLanes() => GraphLayout().Lanes;

    private IEnumerable<GraphVisualEdge> GraphVisualEdges()
    {
        var nodes = GraphVisualNodes().ToDictionary(node => node.Node.Id);
        foreach (var dependency in _dependencies)
        {
            if (!nodes.TryGetValue(dependency.ProviderNodeId, out var provider) ||
                !nodes.TryGetValue(dependency.ConsumerNodeId, out var consumer))
                continue;
            string path;
            int labelX;
            int labelY;
            if (provider.Y == consumer.Y)
            {
                var forward = provider.X < consumer.X;
                var startX = provider.X + (forward ? 220 : 0);
                var endX = consumer.X + (forward ? 0 : 220);
                path = $"M {startX} {provider.Y + 28} L {endX} {consumer.Y + 28}";
                labelX = (startX + endX) / 2;
                labelY = provider.Y + 24;
            }
            else
            {
                var down = provider.Y < consumer.Y;
                var startY = provider.Y + (down ? 56 : 0);
                var endY = consumer.Y + (down ? 0 : 56);
                var offset = Math.Max(30, Math.Abs(endY - startY) / 2) * (down ? 1 : -1);
                path = $"M {provider.X + 110} {startY} C {provider.X + 110} {startY + offset}, {consumer.X + 110} {endY - offset}, {consumer.X + 110} {endY}";
                labelX = (provider.X + consumer.X) / 2 + 110;
                labelY = (startY + endY) / 2 - 4;
            }
            var style = dependency.ApprovalStatus switch
            {
                0 => "dependency-line proposed",
                2 => "dependency-line flagged",
                1 when dependency.RelationshipType is not (1 or 2) || dependency.Severity is not (1 or 2)
                    => "dependency-line unknown",
                1 when dependency.RelationshipType != 2 && dependency.Severity == 2 => "dependency-line soft",
                1 => "dependency-line",
                _ => "dependency-line proposed"
            };
            yield return new GraphVisualEdge(dependency.ProviderNodeId, dependency.ConsumerNodeId, path, style,
                $"{RelationshipText(dependency.RelationshipType)}; {SeverityText(dependency.Severity)}; {ApprovalText(dependency.ApprovalStatus)}",
                labelX, labelY);
        }
    }

    private bool DimGraphNode(Guid id) =>
        _hoveredGraphNode is Guid hovered && hovered != id &&
        !_dependencies.Any(edge => (edge.ProviderNodeId == hovered && edge.ConsumerNodeId == id) ||
            (edge.ConsumerNodeId == hovered && edge.ProviderNodeId == id));

    private bool DimGraphEdge(GraphVisualEdge edge) =>
        _hoveredGraphNode is Guid hovered && edge.ProviderNodeId != hovered && edge.ConsumerNodeId != hovered;

    private static string ShortGraphLabel(string value) => value.Length <= 28 ? value : value[..25] + "...";

    private static string RequestFlow(DependencyResponse edge) => edge.RequestDirection switch
    {
        0 => "Not recorded",
        1 => $"{edge.ProviderName} → {edge.ConsumerName}",
        2 => $"{edge.ConsumerName} → {edge.ProviderName}",
        3 => $"{edge.ProviderName} ↔ {edge.ConsumerName}",
        _ => "Not available at your access level"
    };

    private static string NetworkField(DependencyResponse edge, string? value) =>
        edge.RequestDirection is null ? "Not available at your access level" : value ?? "Not recorded";

    private static string NetworkPortText(DependencyResponse edge) =>
        edge.NetworkPort is int port && edge.RequestDirection is 0 or 3
            ? $"{port} (destination not specified)"
            : NetworkField(edge, edge.NetworkPort?.ToString());

    private static string LayerName(GraphNode node) => node.NodeKind switch
    {
        "BusinessCapability" => "Business capabilities",
        "BusinessService" => "Business services",
        "UserApplication" => "Applications",
        "AutomatedProcess" or "ManualProcess" => "Processes and integrations",
        "TechComponent" when node.TechnologySublayer == 1 => "Hosted services",
        "TechComponent" when node.TechnologySublayer == 2 => "Compute / OS hosts",
        "TechComponent" => "Unclassified technology",
        _ => "Other visible inventory"
    };

    private static int LayerOrder(string layer) => layer switch
    {
        "Business capabilities" => 0,
        "Business services" => 1,
        "Applications" => 2,
        "Processes and integrations" => 3,
        "Hosted services" => 4,
        "Compute / OS hosts" => 5,
        "Unclassified technology" => 6,
        _ => 7
    };

    private static string LayerId(string layer) => layer switch
    {
        "Business capabilities" => "layer-business-capabilities",
        "Business services" => "layer-business-services",
        "Applications" => "layer-applications",
        "Processes and integrations" => "layer-processes",
        "Hosted services" => "layer-hosted-services",
        "Compute / OS hosts" => "layer-compute-hosts",
        "Unclassified technology" => "layer-unclassified-technology",
        _ => "layer-other"
    };

    private static string ApprovalText(short approvalStatus) => approvalStatus switch
    {
        1 => "approved",
        0 => "proposed, not propagating",
        2 => "flagged for review, not propagating",
        _ => "unknown approval"
    };

    private static string SeverityText(short severity) => severity switch
    {
        1 => "Hard",
        2 => "Soft",
        _ => "Unknown severity"
    };

    private static string RelationshipText(short? relationship) => relationship switch
    {
        1 => "Depends on",
        2 => "Hosted on",
        _ => "Unknown relationship"
    };

    private static string PropagationText(DependencyResponse dependency) =>
        dependency.ApprovalStatus != 1 ? "not propagating" :
        dependency.RelationshipType == 2 ? "full propagation" :
        dependency.RelationshipType == 1 && dependency.Severity == 1 ? "full propagation" :
        dependency.RelationshipType == 1 && dependency.Severity == 2 ? "outage capped at Degraded" : "unknown propagation";

    private static string StatusText(string? status) => string.IsNullOrWhiteSpace(status) ? "Unknown" : status;

    private static string? SafeExternalUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            ? uri.AbsoluteUri
            : null;

    private static string? ValidEmail(string? value) =>
        MailAddress.TryCreate(value, out var address) ? address.Address : null;

    private string VendorName(Guid? vendorId) => vendorId is Guid id
        ? _vendors.FirstOrDefault(vendor => vendor.Id == id)?.Name ?? "Vendor name unavailable"
        : "Not specified";

    private static string BoolText(bool? value) => value switch
    {
        true => "Yes",
        false => "No",
        null => "Not recorded"
    };

    private string OwnerMailto(string email)
    {
        var subject = Uri.EscapeDataString($"Accord service support: {_selectedService?.Name ?? "service"}");
        var body = Uri.EscapeDataString($"Service: {_selectedService?.Name ?? "service"}\nStatus: {StatusText(_selectedService?.EffectiveStatus)}");
        return $"mailto:{Uri.EscapeDataString(email)}?subject={subject}&body={body}";
    }

    private async Task ExportServiceCsvAsync()
    {
        _serviceExportError = null;
        var csv = new StringBuilder("Name,Kind,Effective status\r\n");
        foreach (var service in _services.OrderBy(service => service.Name))
            csv.Append(Csv(service.Name)).Append(',').Append(Csv(service.NodeKind)).Append(',')
                .Append(Csv(service.EffectiveStatus)).Append("\r\n");
        await DownloadCsvAsync("accord-visible-services.csv", csv.ToString(), error => _serviceExportError = error);
    }

    private async Task ExportImpactCsvAsync()
    {
        _impactExportError = null;
        Dictionary<Guid, string> contacts = [];
        if (_includeOwnerContacts)
        {
            try
            {
                contacts = await LoadAuthorizedOwnerContactsAsync();
            }
            catch (HttpRequestException)
            {
                _impactExportError = "Unable to load authorized owner contacts. No CSV was created.";
                return;
            }
            catch (JsonException)
            {
                _impactExportError = "The Accord API returned an unexpected response. No CSV was created.";
                return;
            }
            if (_impactExportError is not null) return;
        }

        var header = "Incident,Type,Status,Starts at,Ends at,Service,Impact status,Directly affected";
        if (_includeOwnerContacts) header += ",Authorized owner emails";
        var csv = new StringBuilder(header + "\r\n");
        foreach (var outage in _outages.OrderBy(outage => outage.StartsAt))
        foreach (var node in outage.AffectedNodes.OrderBy(node => node.Name))
        {
            csv.Append(Csv(outage.Title)).Append(',').Append(Csv(outage.Type)).Append(',')
                .Append(Csv(outage.Status)).Append(',').Append(Csv(outage.StartsAt.ToString("O"))).Append(',')
                .Append(Csv(outage.EndsAt?.ToString("O"))).Append(',').Append(Csv(node.Name)).Append(',')
                .Append(Csv(node.ImpactStatus)).Append(',').Append(node.IsDirectlyAffected ? "Yes" : "No");
            if (_includeOwnerContacts) csv.Append(',').Append(Csv(contacts.GetValueOrDefault(node.Id, "")));
            csv.Append("\r\n");
        }
        await DownloadCsvAsync("accord-visible-incident-impacts.csv", csv.ToString(),
            error => _impactExportError = error);
    }

    private async Task<Dictionary<Guid, string>> LoadAuthorizedOwnerContactsAsync()
    {
        var contactEmails = new ConcurrentDictionary<Guid, string>();
        var failedNodeIds = new ConcurrentBag<Guid>();
        var nodeIds = _outages.SelectMany(outage => outage.AffectedNodes).Select(node => node.Id).Distinct().ToArray();
        await Parallel.ForEachAsync(nodeIds,
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            async (nodeId, _) =>
            {
                var response = await Api.GetAsync(nodeId);
                if (!response.IsSuccess)
                {
                    failedNodeIds.Add(nodeId);
                    return;
                }
                var emails = response.Value?.Details?.Owners
                    .Select(owner => ValidEmail(owner.Email))
                    .OfType<string>() ?? [];
                contactEmails[nodeId] = string.Join("; ", emails);
            });
        if (!failedNodeIds.IsEmpty)
            _impactExportError = "Owner contact access could not be verified for every affected service. No CSV was created.";
        return contactEmails.ToDictionary(entry => entry.Key, entry => entry.Value);
    }

    private async Task DownloadCsvAsync(string filename, string contents, Action<string> reportError)
    {
        try
        {
            _operationsModule ??= await JS.InvokeAsync<IJSObjectReference>("import", "./operationsUtils.js");
            await _operationsModule.InvokeVoidAsync("downloadTextFile", filename, contents, "text/csv;charset=utf-8");
        }
        catch (JSException)
        {
            reportError("The CSV export could not be started in this browser.");
        }
    }

    private static string Csv(string? value) => $"\"{(value ?? "").Replace("\"", "\"\"")}\"";

    private sealed record GraphNode(Guid Id, string Name, string NodeKind, string? EffectiveStatus,
        short? TechnologySublayer, short? CriticalityTier);
    private sealed record GraphVisualNode(GraphNode Node, int X, int Y);
    private sealed record GraphVisualLane(string Name, int Y, int Height);
    private sealed record GraphVisualEdge(Guid ProviderNodeId, Guid ConsumerNodeId,
        string Path, string CssClass, string Label, int LabelX, int LabelY);

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _pollingCancellation.Cancel();
        if (_visibilityInitialization is not null) await _visibilityInitialization;
        if (_pollingTask is not null) await _pollingTask;
        if (_visibilitySubscription is not null)
        {
            await _visibilitySubscription.InvokeVoidAsync("dispose");
            await _visibilitySubscription.DisposeAsync();
        }
        _visibilityCallback?.Dispose();
        if (_browserModule is not null) await _browserModule.DisposeAsync();
        if (_operationsModule is not null) await _operationsModule.DisposeAsync();
        _pollingCancellation.Dispose();
    }
}
