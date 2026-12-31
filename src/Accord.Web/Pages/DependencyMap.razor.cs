using System.Net;
using System.Text.Json;
using Accord.Shared.Inventory;
using Accord.Web.Components;
using Accord.Web.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Accord.Web.Pages;

public partial class DependencyMap
{
    [Inject] private InventoryApiService Api { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Parameter] public Guid? RootId { get; set; }
    [Parameter] public string? Direction { get; set; }
    [SupplyParameterFromQuery(Name = "focus")] public string? Focus { get; set; }

    private DependencyMapResponse? _map;
    private DependencyExplorer? _explorer;
    private readonly Dictionary<Guid, int> _distance = [];
    private bool _directOnly, _includeNeighbors;
    private readonly HashSet<Guid> _contextIds = [];
    private string _search = "", _kind = "", _status = "", _lens = "dependency", _scope = "overview";
    private readonly List<Guid?> _pageCursors = [null];
    private Guid? _nextCursor;
    private string? _error, _graphError;
    private Guid? _selectedId;
    private DateTimeOffset? _lastUpdated;
    private bool _loading, _hidden, _disposed, _graphDirty, _graphUpdating;
    private bool _focusSelection;
    private long _graphRevision;
    private long _requestVersion;
    private string? _routeKey;
    private ElementReference _canvas;
    private ElementReference _selectedHeading;
    private IJSObjectReference? _browserModule, _visibilitySubscription, _graphModule, _graph;
    private DotNetObjectReference<DependencyMap>? _callback;
    private readonly CancellationTokenSource _cancellation = new();
    private Task? _polling, _visibilityInitialization;
    private TaskCompletionSource? _graphCompletion;

    private bool IsScoped => RootId is not null;
    private bool Exploring => _scope == "explore";
    private bool _completeMap;
    private IReadOnlyList<NodeReferenceResponse> ScopeNodes { get; set; } = [];

    private string DistanceLabel(Guid id) => _distance[id] switch
    {
        0 => "Starting point",
        1 => "Direct",
        var hops => $"{hops} hops"
    };

    private IReadOnlyList<NodeReferenceResponse> VisibleNodes { get; set; } = [];
    private IReadOnlyList<DependencyResponse> VisibleEdges { get; set; } = [];

    protected override async Task OnParametersSetAsync()
    {
        var key = $"{RootId}/{Direction}/{Focus}";
        if (_routeKey == key) return;
        _routeKey = key;
        _scope = IsScoped ? "overview" : "explore";
        _pageCursors.Clear();
        _pageCursors.Add(null);
        ResetPage();
        ResetFilters();
        if (IsScoped && Direction is not ("upstream" or "downstream"))
        {
            _requestVersion++;
            _loading = false;
            _error = "Choose an upstream or downstream dependency map.";
            return;
        }
        await RefreshCoreAsync(true);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusSelection && _selectedId is not null)
        {
            _focusSelection = false;
            await _selectedHeading.FocusAsync();
        }
        if (firstRender)
        {
            _visibilityInitialization = InitializeVisibilityAsync();
            await _visibilityInitialization;
        }

        if (_disposed || _graphUpdating) return;
        if (_map is null || Exploring)
        {
            await DisposeGraphAsync();
            return;
        }
        if (_graphError is not null) return;
        _graphUpdating = true;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _graphCompletion = completion;
        try
        {
            if (_graph is null)
            {
                _callback ??= DotNetObjectReference.Create(this);
                _graphModule ??= await JS.InvokeAsync<IJSObjectReference>("import", "./graphInterop.js");
                _graph = await _graphModule.InvokeAsync<IJSObjectReference>("create", _canvas, _callback);
                _graphDirty = true;
            }
            if (_graphDirty)
            {
                var revision = _graphRevision;
                var nodes = VisibleNodes.Select(node => new MapVisualNode(node.Id.ToString(),
                    $"{node.Name}\n{AccordStatus.LabelForStatus(node.EffectiveStatus)}" +
                    (IsScoped ? $" · {DistanceLabel(node.Id)}" : "") +
                    (_contextIds.Contains(node.Id) ? " · Neighbor" : ""), node.NodeKind)).ToArray();
                var edges = VisibleEdges.Select(VisualEdge).ToArray();
                await _graph.InvokeVoidAsync("update", nodes, edges);
                if (revision == _graphRevision) _graphDirty = false;
                await _graph.InvokeVoidAsync("select", _selectedId?.ToString());
                if (!_disposed) await InvokeAsync(StateHasChanged);
            }
        }
        catch (JSException)
        {
            _graphError = "The diagram could not be displayed.";
            await DisposeGraphAsync();
            if (!_disposed) await InvokeAsync(StateHasChanged);
        }
        finally
        {
            _graphUpdating = false;
            completion.TrySetResult();
        }
        if (!_disposed && (_map is null || (_graphDirty && _graphError is null)))
            await InvokeAsync(StateHasChanged);
    }

    private async Task InitializeVisibilityAsync()
    {
        try
        {
            _browserModule = await JS.InvokeAsync<IJSObjectReference>("import", "./browserUtils.js");
            if (_disposed) return;
            _callback ??= DotNetObjectReference.Create(this);
            _visibilitySubscription = await _browserModule.InvokeAsync<IJSObjectReference>("observeVisibility", _callback);
            if (_disposed) return;
            _hidden = await _visibilitySubscription.InvokeAsync<bool>("isHidden");
            if (!_disposed) _polling = PollAsync(_cancellation.Token);
        }
        catch (JSException)
        {
            _error = "Automatic refresh could not be initialized. Use Refresh dependency map.";
            if (!_disposed) await InvokeAsync(StateHasChanged);
        }
    }

    private Task RefreshAsync() => RefreshCoreAsync(false);

    private async Task RefreshCoreAsync(bool routeChange)
    {
        if ((_loading && !routeChange) || _disposed) return;
        var version = ++_requestVersion;
        var rootId = RootId;
        var direction = Direction;
        if (rootId is not null && direction is not ("upstream" or "downstream"))
        {
            _error = "Choose an upstream or downstream dependency map.";
            return;
        }
        _loading = true;
        _error = null;
        try
        {
            InventoryApiResponse<DependencyMapResponse> response;
            Guid? nextCursor = null;
            if (rootId is not null || Exploring || _scope == "overview")
                response = await Api.GetDependencyMapAsync();
            else
            {
                var page = await Api.GetDependencyMapPageAsync(_scope, _pageCursors[^1]);
                nextCursor = page.Value?.NextCursor;
                response = new(page.StatusCode, page.Value is null ? null :
                    new DependencyMapResponse(page.Value.Nodes, page.Value.Edges, false), page.Detail);
            }
            if (_disposed || version != _requestVersion) return;
            if (!response.IsSuccess || response.Value is null)
            {
                _error = response.Detail ?? $"Unable to load the dependency map (HTTP {(int)response.StatusCode}).";
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    ResetPage();
            }
            else
            {
                _map = response.Value;
                _distance.Clear();
                ScopeNodes = [];
                _completeMap = _scope is "explore" or "overview";
                if (rootId is Guid root)
                {
                    var visible = _map.Nodes.Select(node => node.Id).ToHashSet();
                    if (!visible.Contains(root))
                    {
                        ResetPage();
                        _error = "This component is unavailable or you do not have permission to view its dependency map.";
                        return;
                    }
                    var edges = _map.Edges.Where(edge => edge.ApprovalStatus == 1);
                    var adjacent = direction == "upstream"
                        ? edges.ToLookup(edge => edge.ConsumerNodeId, edge => edge.ProviderNodeId)
                        : edges.ToLookup(edge => edge.ProviderNodeId, edge => edge.ConsumerNodeId);
                    _distance[root] = 0;
                    var queue = new Queue<Guid>();
                    queue.Enqueue(root);
                    while (queue.TryDequeue(out var current))
                        foreach (var next in adjacent[current])
                            if (visible.Contains(next) && _distance.TryAdd(next, _distance[current] + 1))
                                queue.Enqueue(next);
                    ScopeNodes = _map.Nodes.Where(node => _distance.ContainsKey(node.Id))
                        .OrderBy(node => _distance[node.Id]).ToList();
                }
                else ScopeNodes = _map.Nodes;
                _nextCursor = nextCursor;
                _lastUpdated = DateTimeOffset.UtcNow;
                _graphError = null;
                FiltersChanged();
            }
        }
        catch (HttpRequestException) { if (version == _requestVersion) _error = "Unable to connect to the Accord API."; }
        catch (JsonException) { if (version == _requestVersion) _error = "The Accord API returned an unexpected response."; }
        finally { if (version == _requestVersion) _loading = false; }
    }

    private async Task ScopeChangedAsync()
    {
        if (_scope is "explore" or "overview" && _map is not null && _completeMap)
        {
            if (!Exploring)
            {
                _selectedId = _explorer?.FocusedId;
                _explorer = null;
            }
            _graphError = null;
            ResetFilters();
            return;
        }
        _pageCursors.Clear();
        _pageCursors.Add(null);
        ResetPage();
        ResetFilters();
        await RefreshAsync();
    }

    private async Task NextPageAsync()
    {
        if (_nextCursor is not Guid cursor || _loading) return;
        _pageCursors.Add(cursor);
        ResetPage();
        await RefreshAsync();
    }

    private async Task PreviousPageAsync()
    {
        if (_pageCursors.Count <= 1 || _loading) return;
        _pageCursors.RemoveAt(_pageCursors.Count - 1);
        ResetPage();
        await RefreshAsync();
    }

    private void ResetPage()
    {
        _explorer = null;
        _distance.Clear();
        ScopeNodes = [];
        _completeMap = false;
        _map = null;
        _selectedId = null;
        _nextCursor = null;
        _lastUpdated = null;
        FiltersChanged();
    }

    [JSInvokable]
    public async Task OnVisibilityChanged(bool isHidden)
    {
        if (_disposed) return;
        _hidden = isHidden;
        if (!isHidden)
        {
            await RefreshAsync();
            if (!_disposed) await InvokeAsync(StateHasChanged);
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
                await InvokeAsync(async () =>
                {
                    if (!_hidden && !_disposed)
                    {
                        await RefreshAsync();
                        StateHasChanged();
                    }
                });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private void FiltersChanged()
    {
        _graphRevision++;
        _graphDirty = true;
        _contextIds.Clear();
        if (_map is null || Exploring)
        {
            VisibleNodes = [];
            VisibleEdges = [];
            return;
        }

        var candidates = _directOnly ? ScopeNodes.Where(node => _distance[node.Id] <= 1).ToList() : ScopeNodes;
        var search = _search.Trim();
        var matches = candidates.Where(node =>
            (_kind.Length == 0 || node.NodeKind == _kind) &&
            (_status.Length == 0 || AccordStatus.LabelForStatus(node.EffectiveStatus) == _status) &&
            node.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).Select(node => node.Id).ToHashSet();
        var approved = _map.Edges.Where(edge => edge.ApprovalStatus == 1);
        if (_includeNeighbors && matches.Count > 0 && matches.Count < candidates.Count)
        {
            // Expand only from original matches, never from neighbors added by an earlier edge.
            var allowed = candidates.Select(node => node.Id).ToHashSet();
            foreach (var edge in approved)
            {
                if (matches.Contains(edge.ProviderNodeId)) _contextIds.Add(edge.ConsumerNodeId);
                if (matches.Contains(edge.ConsumerNodeId)) _contextIds.Add(edge.ProviderNodeId);
            }
            _contextIds.IntersectWith(allowed);
            _contextIds.ExceptWith(matches);
        }
        bool Visible(Guid id) => matches.Contains(id) || _contextIds.Contains(id);
        VisibleNodes = candidates.Where(node => Visible(node.Id)).ToList();
        VisibleEdges = approved.Where(edge => Visible(edge.ProviderNodeId) && Visible(edge.ConsumerNodeId)).ToList();
        if (_selectedId is Guid id && !Visible(id)) _selectedId = null;
    }

    private void ResetFilters()
    {
        _search = _kind = _status = "";
        _directOnly = _includeNeighbors = false;
        FiltersChanged();
    }

    private async Task SelectNodeAsync(Guid id)
    {
        if (VisibleNodes.All(node => node.Id != id)) return;
        _selectedId = id;
        if (_graph is not null) await _graph.InvokeVoidAsync("select", id.ToString());
    }

    private Task SelectNodeFromTableAsync(Guid id)
    {
        if (IsScoped)
        {
            if (VisibleNodes.Any(node => node.Id == id)) Navigation.NavigateTo($"/inventory/{id}");
            return Task.CompletedTask;
        }
        _focusSelection = true;
        return SelectNodeAsync(id);
    }

    [JSInvokable]
    public async Task SelectNodeFromGraph(string id)
    {
        if (Guid.TryParse(id, out var nodeId))
        {
            if (IsScoped)
            {
                if (VisibleNodes.Any(node => node.Id == nodeId)) Navigation.NavigateTo($"/inventory/{nodeId}");
                return;
            }
            await SelectNodeAsync(nodeId);
            if (!_disposed) await InvokeAsync(StateHasChanged);
        }
    }

    private string EdgeDirection(DependencyResponse edge) => _lens != "network"
        ? $"{edge.ProviderName} → {edge.ConsumerName}"
        : edge.RequestDirection switch
        {
            0 => "Not recorded",
            1 => $"{edge.ProviderName} → {edge.ConsumerName}",
            2 => $"{edge.ConsumerName} → {edge.ProviderName}",
            3 => $"{edge.ProviderName} ↔ {edge.ConsumerName}",
            _ => "Not available at your access level"
        };

    private static string RelationshipText(DependencyResponse edge) =>
        edge.RelationshipType is null ? "Not available at your access level" :
        edge.RelationshipType == 2 ? "Hosting" : $"Depends on; {(edge.Severity == 1 ? "Hard" : "Soft")}";

    private static string NetworkField(DependencyResponse edge, string? value) =>
        edge.RequestDirection is null ? "Not available at your access level" : value ?? "Not recorded";

    private static string PortText(DependencyResponse edge) =>
        edge.NetworkPort is int port && edge.RequestDirection is 0 or 3
            ? $"{port} (destination not specified)"
            : NetworkField(edge, edge.NetworkPort?.ToString());

    private MapVisualEdge VisualEdge(DependencyResponse edge)
    {
        var reverse = _lens == "network" && edge.RequestDirection == 2;
        var source = reverse ? edge.ConsumerNodeId : edge.ProviderNodeId;
        var target = reverse ? edge.ProviderNodeId : edge.ConsumerNodeId;
        var sourceArrow = _lens == "network" && edge.RequestDirection == 3 ? "triangle" : "none";
        var targetArrow = _lens == "network" && edge.RequestDirection is not (1 or 2 or 3) ? "none" : "triangle";
        var label = _lens == "network"
            ? $"{NetworkField(edge, edge.NetworkProtocol)}; {PortText(edge)}"
            : edge.RelationshipType is null ? "Relationship" : edge.RelationshipType == 2 ? "Hosting" : "";
        if (_lens == "network" && edge.RequestDirection is not null && edge.EncryptionRequirement is { } requirement)
            label += $"; {requirement}";
        return new(edge.Id.ToString(), source.ToString(), target.ToString(), label,
            _lens != "dependency" ? "solid" : edge.RelationshipType is null ? "dotted" :
                edge.Severity == 2 ? "dashed" : "solid", sourceArrow, targetArrow,
            edge.RelationshipType == 2 && edge.RequestDirection is not null,
            edge.ProviderNodeId.ToString(), edge.ConsumerNodeId.ToString());
    }

    private async Task DisposeGraphAsync()
    {
        if (_graph is null) return;
        var graph = _graph;
        _graph = null;
        try { await graph.InvokeVoidAsync("dispose"); }
        finally { await graph.DisposeAsync(); }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _cancellation.Cancel();
        if (_visibilityInitialization is not null) await _visibilityInitialization;
        if (_graphCompletion is not null) await _graphCompletion.Task;
        if (_polling is not null) await _polling;
        if (_visibilitySubscription is not null)
        {
            await _visibilitySubscription.InvokeVoidAsync("dispose");
            await _visibilitySubscription.DisposeAsync();
        }
        await DisposeGraphAsync();
        _callback?.Dispose();
        if (_graphModule is not null) await _graphModule.DisposeAsync();
        if (_browserModule is not null) await _browserModule.DisposeAsync();
        _cancellation.Dispose();
    }

    private sealed record MapVisualNode(string Id, string Label, string Kind);
    private sealed record MapVisualEdge(string Id, string Source, string Target, string Label,
        string LineStyle, string SourceArrow, string TargetArrow, bool HostingBoundary, string Host, string Hosted);
}
