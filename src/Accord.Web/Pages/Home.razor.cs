using System.Net;
using System.Text.Json;
using Accord.Shared;
using Accord.Web.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Accord.Web.Pages;

public partial class Home
{
    [Inject] private DemoApiService Api { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private List<DemoPersona> _personas = [];
    private string _selectedPersona = "";
    private DemoSession? _session;
    private DemoStatus? _status;
    private string? _error;
    private bool _loading = true;
    private string _newName = "";
    private string _newKind = "UserApplication";
    private Guid? _sourceId;
    private Guid? _targetId;
    private string _severity = "Hard";
    private Guid? _permissionNodeId;
    private short _permissionLevel = 1;
    private string _triageSearch = "";
    private string _incidentTitle = "";
    private Guid? _incidentNodeId;
    private string _incidentSeverity = "Degraded";
    private Guid? _timelineIncidentId;
    private List<DemoIncidentUpdateResponse>? _timeline;
    private string _timelineMessage = "";
    private readonly CancellationTokenSource _pollingCancellation = new();
    private readonly HashSet<Guid> _resolvingIncidentIds = [];
    private readonly HashSet<string> _dirty = [];
    private Task? _visibilityInitialization;
    private Task? _pollingTask;
    private IJSObjectReference? _visibilitySubscription;
    private IJSObjectReference? _browserModule;
    private DotNetObjectReference<Home>? _visibilityCallback;
    private bool _hidden;
    private bool _disposed;
    private bool _signingIn;
    private bool _signingOut;
    private bool _refreshing;
    private bool _changingOutage;
    private bool _addingService;
    private bool _addingEdge;
    private bool _settingPermission;
    private bool _addingIncident;
    private bool _loadingTimeline;
    private bool _addingTimelineUpdate;
    private long _sessionVersion;
    private long _statusRequestVersion;
    private long _timelineRequestVersion;

    private bool IsTriage => Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].TrimEnd('/')
        .Equals("demo-triage", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<DemoService> FilterServices(DemoStatus snapshot)
    {
        var search = _triageSearch.Trim();
        return snapshot.Services.Where(service =>
            service.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            service.Kind.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            (service.DirectStatus?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
            service.EffectiveStatus.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private string ServiceName(Guid id) => _status?.Services.FirstOrDefault(service => service.Id == id)?.Name ?? "Unknown service";
    private void MarkDirty(string section) => _dirty.Add(section);
    private void DiscardTimelineDraft() { _timelineMessage = ""; _dirty.Remove("timeline"); }

    private async Task<bool> ConfirmAsync(string message)
    {
        try { return await JS.InvokeAsync<bool>("confirm", message); }
        catch (JSException) { _error = "Unable to open the confirmation. Your changes remain on this page."; return false; }
    }

    private async Task ConfirmNavigationAsync(LocationChangingContext context)
    {
        if (_dirty.Count == 0 || Navigation.ToAbsoluteUri(context.TargetLocation).GetLeftPart(UriPartial.Query) ==
            Navigation.ToAbsoluteUri(Navigation.Uri).GetLeftPart(UriPartial.Query)) return;
        if (await ConfirmAsync("You have unsaved demo changes. Discard them?")) _dirty.Clear();
        else context.PreventNavigation();
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return Task.CompletedTask;
        _visibilityInitialization = InitializeVisibilityAsync();
        return _visibilityInitialization;
    }

    private async Task InitializeVisibilityAsync()
    {
        _browserModule = await JS.InvokeAsync<IJSObjectReference>("import", "./browserUtils.js");
        if (_disposed) return;
        _visibilityCallback = DotNetObjectReference.Create(this);
        _visibilitySubscription = await _browserModule.InvokeAsync<IJSObjectReference>("observeVisibility", _visibilityCallback);
        if (_disposed) return;
        _hidden = await _visibilitySubscription.InvokeAsync<bool>("isHidden");
        if (!_disposed) _pollingTask = PollAsync(_pollingCancellation.Token);
    }

    [JSInvokable]
    public async Task OnVisibilityChanged(bool isHidden)
    {
        if (_disposed) return;
        _hidden = isHidden;
        if (!_hidden && _session is not null)
        {
            await LoadStatusAsync();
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
                    if (!_hidden && _session is not null)
                    {
                        await LoadStatusAsync(cancellationToken);
                        StateHasChanged();
                    }
                });
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Navigation.LocationChanged -= OnLocationChanged;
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
        _pollingCancellation.Dispose();
    }

    private bool IsCurrentSession(long version) => !_disposed && version == _sessionVersion;

    private void ClearTimeline()
    {
        _timelineRequestVersion++;
        _timeline = null;
        _timelineMessage = "";
        _dirty.Remove("timeline");
    }

    private void ClearSession()
    {
        _sessionVersion++;
        _statusRequestVersion++;
        _session = null;
        _status = null;
        _dirty.Clear();
        _timelineIncidentId = null;
        ClearTimeline();
    }

    private void ApplyStatus(DemoStatus updatedStatus)
    {
        _status = updatedStatus;
        if (_timelineIncidentId is not null && !_status.Incidents.Any(incident => incident.Id == _timelineIncidentId))
        {
            _timelineIncidentId = null;
            ClearTimeline();
        }
    }

    private async Task<DemoApiResponse<T>?> RequestAsync<T>(
        Func<Task<DemoApiResponse<T>>> action, long sessionVersion, string failure, bool authenticated = true)
    {
        try
        {
            var response = await action();
            if (!IsCurrentSession(sessionVersion)) return null;
            if (response.IsSuccess) return response;
            if (authenticated && response.StatusCode == HttpStatusCode.Unauthorized)
            {
                ClearSession();
                _error = "Your demo session has expired. Select a persona to sign in again.";
            }
            else
            {
                _error = response.Detail ?? $"{failure} (HTTP {(int)response.StatusCode}).";
            }
        }
        catch (HttpRequestException)
        {
            if (IsCurrentSession(sessionVersion)) _error = "Unable to connect to the demo server.";
        }
        catch (JsonException)
        {
            if (IsCurrentSession(sessionVersion)) _error = "The demo server returned an unexpected response.";
        }
        return null;
    }

    private async Task<bool> ChangeStatusAsync(Func<Task<DemoApiResponse<DemoStatus>>> action)
    {
        var version = _sessionVersion;
        var requestVersion = ++_statusRequestVersion;
        _error = null;
        var response = await RequestAsync(action, version, "Unable to save");
        if (response?.Value is null) return false;
        if (requestVersion == _statusRequestVersion) ApplyStatus(response.Value);
        // A fresh read reconciles concurrent, independent changes in their commit order.
        await LoadStatusAsync();
        return IsCurrentSession(version);
    }

    private async Task AddServiceAsync()
    {
        if (_addingService) return;
        _addingService = true;
        try
        {
            if (await ChangeStatusAsync(() => Api.AddServiceAsync(new(_newName, _newKind))))
            { _newName = ""; _dirty.Remove("service"); }
        }
        finally { _addingService = false; }
    }

    private async Task AddIncidentAsync()
    {
        if (_addingIncident) return;
        if (_incidentNodeId is null)
        {
            _error = "Select an affected service.";
            return;
        }
        _addingIncident = true;
        try
        {
            if (await ChangeStatusAsync(() => Api.AddIncidentAsync(new(_incidentNodeId.Value, _incidentTitle, _incidentSeverity))))
            { _incidentTitle = ""; _dirty.Remove("incident"); }
        }
        finally { _addingIncident = false; }
    }

    private async Task ResolveIncidentAsync(Guid id)
    {
        if (_resolvingIncidentIds.Contains(id) || (_addingTimelineUpdate && _timelineIncidentId == id)) return;
        if (_timelineIncidentId == id && _dirty.Contains("timeline") &&
            !await ConfirmAsync("Resolving this incident discards the unsent timeline update. Continue?")) return;
        _resolvingIncidentIds.Add(id);
        try
        {
            if (await ChangeStatusAsync(() => Api.ResolveIncidentAsync(id)) && _timelineIncidentId == id)
                DiscardTimelineDraft();
        }
        finally { _resolvingIncidentIds.Remove(id); }
    }

    private async Task LoadTimelineAsync()
    {
        if (_loadingTimeline || _addingTimelineUpdate) return;
        var id = _timelineIncidentId;
        if (id is null)
        {
            _error = "Select an incident.";
            return;
        }
        _loadingTimeline = true;
        try { await FetchTimelineAsync(id.Value); }
        finally { _loadingTimeline = false; }
    }

    private async Task FetchTimelineAsync(Guid id)
    {
        var sessionVersion = _sessionVersion;
        var requestVersion = ++_timelineRequestVersion;
        _error = null;
        var response = await RequestAsync(() => Api.GetTimelineAsync(id), sessionVersion, "Unable to load the incident timeline");
        if (response?.Value is not null && id == _timelineIncidentId && requestVersion == _timelineRequestVersion)
            _timeline = response.Value;
        else if (IsCurrentSession(sessionVersion) && id == _timelineIncidentId && requestVersion == _timelineRequestVersion)
            _timeline = null;
    }

    private async Task AddTimelineUpdateAsync()
    {
        var id = _timelineIncidentId;
        if (id is null || _addingTimelineUpdate || _loadingTimeline || _resolvingIncidentIds.Contains(id.Value)) return;
        _addingTimelineUpdate = true;
        var version = _sessionVersion;
        _error = null;
        try
        {
            var response = await RequestAsync(() => Api.AddTimelineUpdateAsync(id.Value, new(_timelineMessage)), version, "Unable to add update");
            if (response is not null && id == _timelineIncidentId && IsCurrentSession(version))
            {
                _timelineMessage = "";
                _dirty.Remove("timeline");
                await FetchTimelineAsync(id.Value);
            }
        }
        finally { _addingTimelineUpdate = false; }
    }

    private async Task AddEdgeAsync()
    {
        if (_addingEdge) return;
        if (_sourceId is null || _targetId is null)
        {
            _error = "Select an upstream provider and a downstream consumer.";
            return;
        }
        _addingEdge = true;
        try { if (await ChangeStatusAsync(() => Api.AddEdgeAsync(new(_sourceId.Value, _targetId.Value, _severity)))) _dirty.Remove("edge"); }
        finally { _addingEdge = false; }
    }

    private async Task SetPermissionAsync()
    {
        if (_settingPermission) return;
        if (_permissionNodeId is null)
        {
            _error = "Select an owned service.";
            return;
        }
        if (!await ConfirmAsync("Change the demo partner group's access? This may hide the service from its members.")) return;
        _settingPermission = true;
        try { if (await ChangeStatusAsync(() => Api.SetPermissionAsync(_permissionNodeId.Value, new(_permissionLevel)))) _dirty.Remove("permission"); }
        finally { _settingPermission = false; }
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs args) => StateHasChanged();

    protected override async Task OnInitializedAsync()
    {
        Navigation.LocationChanged += OnLocationChanged;
        var version = _sessionVersion;
        try
        {
            var personas = await RequestAsync(() => Api.GetPersonasAsync(), version, "Unable to load personas", false);
            if (personas?.Value is null) return;
            _personas = personas.Value;
            _selectedPersona = _personas.FirstOrDefault()?.Id ?? "";
            var response = await Api.GetSessionAsync();
            if (!IsCurrentSession(version)) return;
            if (response.IsSuccess && response.Value is not null)
            {
                _session = response.Value;
                _sessionVersion++;
                await LoadStatusAsync();
            }
            else if (response.StatusCode != HttpStatusCode.Unauthorized)
                _error = response.Detail ?? $"Unable to load session (HTTP {(int)response.StatusCode}).";
        }
        catch (HttpRequestException)
        {
            if (IsCurrentSession(version)) _error = "Unable to connect to the demo server. Check that it is running and refresh the page.";
        }
        catch (JsonException)
        {
            if (IsCurrentSession(version)) _error = "The demo server returned an unexpected response.";
        }
        finally { _loading = false; }
    }

    private async Task SignInAsync()
    {
        if (_signingIn || _signingOut) return;
        _signingIn = true;
        _error = null;
        var version = _sessionVersion;
        try
        {
            var response = await RequestAsync(() => Api.SignInAsync(_selectedPersona), version, "Sign-in failed", false);
            if (response?.Value is null) return;
            _session = response.Value;
            _sessionVersion++;
            await LoadStatusAsync();
        }
        finally { _signingIn = false; }
    }

    private async Task SignOutAsync()
    {
        if (_signingOut) return;
        if (_dirty.Count > 0 && !await ConfirmAsync("You have unsaved demo changes. Discard them?")) return;
        _signingOut = true;
        _error = null;
        var version = _sessionVersion;
        try
        {
            var response = await RequestAsync(() => Api.SignOutAsync(), version, "Sign-out failed");
            if (response is not null) ClearSession();
        }
        finally { _signingOut = false; }
    }

    private async Task RefreshStatusAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try { await LoadStatusAsync(); }
        finally { _refreshing = false; }
    }

    private async Task LoadStatusAsync(CancellationToken cancellationToken = default)
    {
        var sessionVersion = _sessionVersion;
        var requestVersion = ++_statusRequestVersion;
        _error = null;
        var response = await RequestAsync(() => Api.GetStatusAsync(cancellationToken), sessionVersion, "Unable to load status");
        if (response?.Value is not null && IsCurrentSession(sessionVersion) && requestVersion == _statusRequestVersion)
            ApplyStatus(response.Value);
    }

    private async Task ToggleOutageAsync()
    {
        if (_status is null || _changingOutage) return;
        var active = _status.OutageActive != true;
        _changingOutage = true;
        try { await ChangeStatusAsync(() => Api.SetOutageAsync(active)); }
        finally { _changingOutage = false; }
    }
}
