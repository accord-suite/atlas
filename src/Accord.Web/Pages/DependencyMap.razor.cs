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

    private DependencyMapResponse? _map;
    private string _search = "", _kind = "", _status = "", _lens = "dependency", _scope = "overview";
    private readonly List<Guid?> _pageCursors = [null];
    private Guid? _nextCursor;
    private string? _error, _graphError;
    private Guid? _selectedId;
    private DateTimeOffset? _lastUpdated;
    private bool _loading, _hidden, _disposed, _graphDirty, _graphUpdating;
    private bool _focusSelection;
    private long _graphRevision;
    private ElementReference _canvas;
    private ElementReference _selectedHeading;
    private IJSObjectReference? _browserModule, _visibilitySubscription, _graphModule, _graph;
    private DotNetObjectReference<DependencyMap>? _callback;
    private readonly CancellationTokenSource _cancellation = new();
    private Task? _polling, _visibilityInitialization;
    private TaskCompletionSource? _graphCompletion;

    private List<NodeReferenceResponse> VisibleNodes => _map?.Nodes.Where(node =>
        (_kind.Length == 0 || node.NodeKind == _kind) &&
        (_status.Length == 0 || AccordStatus.LabelForStatus(node.EffectiveStatus) == _status) &&
        node.Name.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() ?? [];

    private List<DependencyResponse> VisibleEdges
    {
        get
        {
            var ids = VisibleNodes.Select(node => node.Id).ToHashSet();
            return _map?.Edges.Where(edge => ids.Contains(edge.ProviderNodeId) && ids.Contains(edge.ConsumerNodeId))
                .ToList() ?? [];
        }
    }

    protected override Task OnInitializedAsync() => RefreshAsync();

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
        if (_map is null)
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
                    $"{node.Name}\n{AccordStatus.LabelForStatus(node.EffectiveStatus)}", node.NodeKind)).ToArray();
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

    private async Task RefreshAsync()
    {
        if (_loading || _disposed) return;
        _loading = true;
        _error = null;
        try
        {
            InventoryApiResponse<DependencyMapResponse> response;
            Guid? nextCursor = null;
            if (_scope == "overview")
                response = await Api.GetDependencyMapAsync();
            else
            {
                var page = await Api.GetDependencyMapPageAsync(_scope, _pageCursors[^1]);
                nextCursor = page.Value?.NextCursor;
                response = new(page.StatusCode, page.Value is null ? null :
                    new DependencyMapResponse(page.Value.Nodes, page.Value.Edges, false), page.Detail);
            }
            if (_disposed) return;
            if (!response.IsSuccess || response.Value is null)
            {
                _error = response.Detail ?? $"Unable to load the dependency map (HTTP {(int)response.StatusCode}).";
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    _map = null;
                    _selectedId = null;
                    _lastUpdated = null;
                    _nextCursor = null;
                }
            }
            else
            {
                _map = response.Value;
                _nextCursor = nextCursor;
                _lastUpdated = DateTimeOffset.UtcNow;
                _graphError = null;
                FiltersChanged();
            }
        }
        catch (HttpRequestException) { _error = "Unable to connect to the Accord API."; }
        catch (JsonException) { _error = "The Accord API returned an unexpected response."; }
        finally { _loading = false; }
    }

    private async Task ScopeChangedAsync()
    {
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
        if (_selectedId is Guid id && VisibleNodes.All(node => node.Id != id)) _selectedId = null;
        _graphRevision++;
        _graphDirty = true;
    }

    private void ResetFilters()
    {
        _search = _kind = _status = "";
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
        _focusSelection = true;
        return SelectNodeAsync(id);
    }

    [JSInvokable]
    public async Task SelectNodeFromGraph(string id)
    {
        if (Guid.TryParse(id, out var nodeId))
        {
            await SelectNodeAsync(nodeId);
            if (!_disposed) await InvokeAsync(StateHasChanged);
        }
    }

    private Task FitAsync() => _graph?.InvokeVoidAsync("fit").AsTask() ?? Task.CompletedTask;
    private Task ZoomInAsync() => _graph?.InvokeVoidAsync("zoom", 1.25).AsTask() ?? Task.CompletedTask;
    private Task ZoomOutAsync() => _graph?.InvokeVoidAsync("zoom", 0.8).AsTask() ?? Task.CompletedTask;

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

    private static string ApprovalText(short approval) => approval switch
    {
        0 => "Proposed",
        1 => "Approved",
        2 => "Flagged for review",
        _ => "Unknown"
    };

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
            : $"{RelationshipText(edge)}; {ApprovalText(edge.ApprovalStatus)}";
        return new(edge.Id.ToString(), source.ToString(), target.ToString(), label,
            edge.ApprovalStatus != 1 || (_lens == "dependency" && (edge.RelationshipType is null ||
                edge.RelationshipType != 2 && edge.Severity == 2))
                ? "dashed" : "solid", sourceArrow, targetArrow,
            edge.RelationshipType == 2 && edge.ApprovalStatus == 1 && edge.RequestDirection is not null,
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
