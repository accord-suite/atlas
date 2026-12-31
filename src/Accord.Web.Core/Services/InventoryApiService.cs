using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Accord.Shared.Inventory;

namespace Accord.Web.Core.Services;

public sealed record InventoryApiResponse<T>(HttpStatusCode StatusCode, T? Value, string? Detail)
{
    public bool IsSuccess => (int)StatusCode is >= 200 and < 300;
}

public sealed record InventoryNodeView(NodeReferenceResponse? Reference, NodeDetailsResponse? Details);

public class InventoryApiService(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<InventoryApiResponse<PartnerDashboard>> GetPartnerDashboardAsync() =>
        SendAsync<PartnerDashboard>(HttpMethod.Get, "api/v1/governance/partners", null);

    public Task<InventoryApiResponse<List<CampaignSummary>>> GetCampaignsAsync() =>
        SendAsync<List<CampaignSummary>>(HttpMethod.Get, "api/v1/governance/campaigns", null);

    public Task<InventoryApiResponse<CampaignDetails>> GetCampaignAsync(Guid id) =>
        SendAsync<CampaignDetails>(HttpMethod.Get, $"api/v1/governance/campaigns/{id}", null);

    public Task<InventoryApiResponse<bool>> LaunchCampaignAsync(StartCampaignRequest request) =>
        SendWithoutContentAsync("api/v1/governance/campaigns", request);

    public Task<InventoryApiResponse<bool>> AttestAsync(Guid campaignId, Guid nodeId, AttestNodeRequest request) =>
        SendWithoutContentAsync($"api/v1/governance/campaigns/{campaignId}/nodes/{nodeId}", request);

    public virtual Task<InventoryApiResponse<List<NodeReferenceResponse>>> ListAsync() =>
        SendAsync<List<NodeReferenceResponse>>(HttpMethod.Get, "api/v1/nodes", null);

    public virtual Task<InventoryApiResponse<List<InventoryListItemResponse>>> ListInventoryAsync() =>
        SendAsync<List<InventoryListItemResponse>>(HttpMethod.Get, "api/v1/nodes/inventory", null);

    public virtual Task<InventoryApiResponse<List<NodeReferenceResponse>>> ListOwnedAsync() =>
        SendAsync<List<NodeReferenceResponse>>(HttpMethod.Get, "api/v1/nodes/mine", null);

    public virtual Task<InventoryApiResponse<List<OperationalNodeResponse>>> ListOperationalAsync() =>
        SendAsync<List<OperationalNodeResponse>>(HttpMethod.Get, "api/v1/nodes/operational", null);

    public virtual Task<InventoryApiResponse<List<DirectoryNodeResponse>>> ListDirectoryAsync() =>
        SendAsync<List<DirectoryNodeResponse>>(HttpMethod.Get, "api/v1/nodes/directory", null);

    public virtual Task<InventoryApiResponse<List<DependencyResponse>>> GetDependenciesAsync(Guid id) =>
        SendAsync<List<DependencyResponse>>(HttpMethod.Get, $"api/v1/nodes/{id}/dependencies", null);

    public virtual Task<InventoryApiResponse<DependencyMapResponse>> GetDependencyMapAsync() =>
        SendAsync<DependencyMapResponse>(HttpMethod.Get, "api/v1/nodes/dependency-map", null);

    public virtual Task<InventoryApiResponse<ComponentStatusResponse>> GetComponentStatusAsync(Guid id) =>
        SendAsync<ComponentStatusResponse>(HttpMethod.Get, $"api/v1/nodes/{id}/status-page", null);

    public virtual Task<InventoryApiResponse<DependencyMapPageResponse>> GetDependencyMapPageAsync(string kind, Guid? after) =>
        SendAsync<DependencyMapPageResponse>(HttpMethod.Get,
            $"api/v1/nodes/dependency-map/page?kind={Uri.EscapeDataString(kind)}{(after is Guid cursor ? $"&after={cursor}" : "")}", null);

    public virtual Task<InventoryApiResponse<List<NodeStatusHistoryEntry>>> GetStatusHistoryAsync(Guid id) =>
        SendAsync<List<NodeStatusHistoryEntry>>(HttpMethod.Get, $"api/v1/nodes/{id}/status-history", null);

    public virtual Task<InventoryApiResponse<CreateDependencyResponse>> CreateDependencyAsync(Guid consumerId, CreateDependencyRequest request) =>
        SendAsync<CreateDependencyResponse>(HttpMethod.Post, $"api/v1/nodes/{consumerId}/dependencies", request);

    public virtual Task<InventoryApiResponse<bool>> UpdateDependencyAsync(
        Guid consumerId, Guid edgeId, UpdateDependencyRequest request) =>
        SendWithoutContentAsync($"api/v1/nodes/{consumerId}/dependencies/{edgeId}/edit", request);

    public virtual Task<InventoryApiResponse<bool>> SetDependencyApprovalAsync(Guid consumerId, Guid edgeId, short approvalStatus) =>
        SendWithoutContentAsync($"api/v1/nodes/{consumerId}/dependencies/{edgeId}/approval",
            new UpdateDependencyApprovalRequest(approvalStatus));

    public virtual Task<InventoryApiResponse<bool>> RemoveDependencyAsync(Guid consumerId, Guid edgeId) =>
        SendWithoutContentAsync($"api/v1/nodes/{consumerId}/dependencies/{edgeId}/remove", new { });

    public virtual Task<InventoryApiResponse<bool>> ClearLegacyStatusAsync(Guid nodeId) =>
        SendWithoutContentAsync($"api/v1/nodes/{nodeId}/status", new SetNodeStatusRequest(null));

    public virtual Task<InventoryApiResponse<InventoryOptionsResponse>> GetOptionsAsync() =>
        SendAsync<InventoryOptionsResponse>(HttpMethod.Get, "api/v1/nodes/options", null);

    public virtual Task<InventoryApiResponse<List<NodeGroupAccessOption>>> GetGroupAccessAsync(Guid id) =>
        SendAsync<List<NodeGroupAccessOption>>(HttpMethod.Get, $"api/v1/nodes/{id}/groups", null);

    public virtual Task<InventoryApiResponse<bool>> SetGroupAccessAsync(
        Guid id, Guid groupId, short? accessLevel, short? expectedAccessLevel) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/groups/{groupId}/checked",
            new SetNodeGroupAccessCheckedRequest(accessLevel, expectedAccessLevel));

    public virtual Task<InventoryApiResponse<OrgUnitAdministrationResponse>> GetOrgUnitAdministrationAsync() =>
        SendAsync<OrgUnitAdministrationResponse>(HttpMethod.Get, "api/v1/org-unit-administration", null);

    public virtual Task<InventoryApiResponse<OrgUnitAdministrationIdResponse>> SaveOrgUnitAsync(Guid? id, SaveOrgUnitRequest request) =>
        SendAsync<OrgUnitAdministrationIdResponse>(HttpMethod.Post, $"api/v1/org-unit-administration/org-units{(id is null ? "" : $"/{id}")}", request);

    public virtual Task<InventoryApiResponse<OrgUnitAdministrationIdResponse>> SaveGroupAsync(Guid? id, SaveGroupRequest request) =>
        SendAsync<OrgUnitAdministrationIdResponse>(HttpMethod.Post, $"api/v1/org-unit-administration/groups{(id is null ? "" : $"/{id}")}", request);

    public virtual Task<InventoryApiResponse<OrgUnitAdministrationIdResponse>> SaveAdminUserAsync(Guid? id, SaveAdminUserRequest request) =>
        SendAsync<OrgUnitAdministrationIdResponse>(HttpMethod.Post, $"api/v1/org-unit-administration/users{(id is null ? "" : $"/{id}")}", request);

    public virtual Task<InventoryApiResponse<OrgUnitAdministrationIdResponse>> DeleteOrgUnitAsync(Guid id) =>
        SendAsync<OrgUnitAdministrationIdResponse>(HttpMethod.Post, $"api/v1/org-unit-administration/org-units/{id}/delete", new { });

    public virtual Task<InventoryApiResponse<OrgUnitAdministrationIdResponse>> DeleteGroupAsync(Guid id) =>
        SendAsync<OrgUnitAdministrationIdResponse>(HttpMethod.Post, $"api/v1/org-unit-administration/groups/{id}/delete", new { });

    public virtual Task<InventoryApiResponse<List<Guid>>> GetGroupMembersAsync(Guid groupId) =>
        SendAsync<List<Guid>>(HttpMethod.Get, $"api/v1/groups/{groupId}/members", null);

    public virtual Task<InventoryApiResponse<bool>> SetGroupMemberAsync(Guid groupId, Guid userId, bool member) =>
        SendWithoutContentAsync($"api/v1/groups/{groupId}/members/{userId}{(member ? "" : "/remove")}", new { });

    public virtual Task<InventoryApiResponse<CustomizationAdministrationResponse>> GetCustomizationAdministrationAsync() =>
        SendAsync<CustomizationAdministrationResponse>(HttpMethod.Get, "api/v1/customization", null);

    public virtual Task<InventoryApiResponse<CustomizationIdResponse>> SaveCustomFieldAsync(Guid? id, SaveCustomFieldRequest request) =>
        SendAsync<CustomizationIdResponse>(HttpMethod.Post, $"api/v1/customization/fields{(id is null ? "" : $"/{id}")}", request);

    public virtual Task<InventoryApiResponse<CustomizationIdResponse>> EditTaxonomyPresetAsync(Guid id, EditTaxonomyPresetRequest request) =>
        SendAsync<CustomizationIdResponse>(HttpMethod.Post, $"api/v1/customization/presets/{id}", request);

    public virtual Task<InventoryApiResponse<CustomizationIdResponse>> EditTaxonomyOptionAsync(Guid id, EditTaxonomyOptionRequest request) =>
        SendAsync<CustomizationIdResponse>(HttpMethod.Post, $"api/v1/customization/options/{id}", request);

    public virtual Task<InventoryApiResponse<CustomizationIdResponse>> SaveCustomValuesAsync(Guid id, SetCustomFieldValuesRequest request) =>
        SendAsync<CustomizationIdResponse>(HttpMethod.Post, $"api/v1/customization/nodes/{id}/values", request);

    public virtual Task<InventoryApiResponse<List<InventoryUserOption>>> GetOwnerOptionsAsync(Guid id) =>
        SendAsync<List<InventoryUserOption>>(HttpMethod.Get, $"api/v1/nodes/{id}/owner-options", null);

    public virtual Task<InventoryApiResponse<List<VendorOption>>> GetVendorsAsync() =>
        SendAsync<List<VendorOption>>(HttpMethod.Get, "api/v1/vendors", null);

    public virtual Task<InventoryApiResponse<CreateVendorResponse>> CreateVendorAsync(CreateVendorRequest request) =>
        SendAsync<CreateVendorResponse>(HttpMethod.Post, "api/v1/vendors", request);

    public virtual Task<InventoryApiResponse<VendorDetailsResponse>> GetVendorDetailsAsync(Guid id) =>
        SendAsync<VendorDetailsResponse>(HttpMethod.Get, $"api/v1/vendors/{id}/details", null);

    public virtual Task<InventoryApiResponse<bool>> UpdateVendorAsync(Guid id, UpdateVendorRequest request) =>
        SendWithoutContentAsync($"api/v1/vendors/{id}/edit", request);

    public virtual Task<InventoryApiResponse<TaxonomyResponse>> GetTaxonomyAsync() =>
        SendAsync<TaxonomyResponse>(HttpMethod.Get, "api/v1/taxonomy", null);

    public virtual Task<InventoryApiResponse<CreateTaxonomyResponse>> CreateComponentOptionAsync(SaveComponentOptionRequest request) =>
        SendAsync<CreateTaxonomyResponse>(HttpMethod.Post, "api/v1/taxonomy/component-options", request);

    public virtual Task<InventoryApiResponse<bool>> UpdateComponentOptionAsync(Guid id, SaveComponentOptionRequest request) =>
        SendWithoutContentAsync($"api/v1/taxonomy/component-options/{id}", request);

    public virtual Task<InventoryApiResponse<bool>> SetHostingRuleAsync(HostingTypeRuleResponse request, bool enabled) =>
        SendWithoutContentAsync($"api/v1/taxonomy/hosting-rules/{enabled.ToString().ToLowerInvariant()}", request);

    public virtual Task<InventoryApiResponse<List<HostingDefaultCandidate>>> GetHostingDefaultCandidatesAsync() =>
        SendAsync<List<HostingDefaultCandidate>>(HttpMethod.Get, "api/v1/taxonomy/hosting-defaults/candidates", null);

    public virtual Task<InventoryApiResponse<bool>> ApplyHostingDefaultsAsync(ApplyHostingDefaultsRequest request) =>
        SendWithoutContentAsync("api/v1/taxonomy/hosting-defaults/apply", request);

    public virtual Task<InventoryApiResponse<List<OutageResponse>>> GetOutagesAsync() =>
        SendAsync<List<OutageResponse>>(HttpMethod.Get, "api/v1/outages", null);

    public virtual Task<InventoryApiResponse<OutageResponse>> GetOutageAsync(Guid id) =>
        SendAsync<OutageResponse>(HttpMethod.Get, $"api/v1/outages/{id}", null);

    public virtual Task<InventoryApiResponse<OutageIdResponse>> CreateOutageAsync(CreateOutageRequest request) =>
        SendAsync<OutageIdResponse>(HttpMethod.Post, "api/v1/outages", request);

    public virtual Task<InventoryApiResponse<bool>> UpdateOutageAsync(Guid id, UpdateOutageRequest request) =>
        SendWithoutContentAsync($"api/v1/outages/{id}/edit", request);

    public virtual Task<InventoryApiResponse<bool>> ActivateOutageAsync(Guid id) =>
        SendWithoutContentAsync($"api/v1/outages/{id}/activate", new { });

    public virtual Task<InventoryApiResponse<bool>> AddOutageUpdateAsync(Guid id, AddOutageUpdateRequest request) =>
        SendWithoutContentAsync($"api/v1/outages/{id}/updates", request);

    public virtual Task<InventoryApiResponse<bool>> ResolveOutageAsync(Guid id, uint rowVersion) =>
        SendWithoutContentAsync($"api/v1/outages/{id}/resolve", new ResolveOutageRequest(rowVersion));

    public virtual Task<InventoryApiResponse<bool>> MarkNotActuallyAffectedAsync(Guid outageId, Guid nodeId) =>
        SendWithoutContentAsync($"api/v1/outages/{outageId}/not-actually-affected/{nodeId}", new { });

    public virtual Task<InventoryApiResponse<bool>> CreateHealthChecksAsync(
        Guid outageId, CreateOutageHealthChecksRequest request) =>
        SendWithoutContentAsync($"api/v1/outages/{outageId}/health-check-requests", request);

    public virtual Task<InventoryApiResponse<List<OutageHealthCheckRequestResponse>>> GetHealthChecksAsync(Guid outageId) =>
        SendAsync<List<OutageHealthCheckRequestResponse>>(HttpMethod.Get,
            $"api/v1/outages/{outageId}/health-check-requests", null);

    public virtual Task<InventoryApiResponse<List<OutageHealthCheckRequestResponse>>> GetMyHealthChecksAsync() =>
        SendAsync<List<OutageHealthCheckRequestResponse>>(HttpMethod.Get, "api/v1/outages/health-check-requests/mine", null);

    public virtual Task<InventoryApiResponse<OutageMuteStateResponse>> GetOutageMuteAsync(Guid outageId) =>
        SendAsync<OutageMuteStateResponse>(HttpMethod.Get, $"api/v1/notifications/outages/{outageId}/mute", null);

    public virtual Task<InventoryApiResponse<MuteOutageNotificationsResponse>> MuteOutageAsync(Guid outageId) =>
        SendAsync<MuteOutageNotificationsResponse>(HttpMethod.Put,
            $"api/v1/notifications/outages/{outageId}/mute", new MuteOutageNotificationsRequest(null));

    public virtual Task<InventoryApiResponse<bool>> UnmuteOutageAsync(Guid outageId) =>
        SendDeleteAsync($"api/v1/notifications/outages/{outageId}/mute");

    public virtual Task<InventoryApiResponse<bool>> SubmitHealthCheckAsync(
        Guid requestId, SubmitOutageHealthCheckResponseRequest request) =>
        SendWithoutContentAsync($"api/v1/outages/health-check-requests/{requestId}/response", request);

    public virtual Task<InventoryApiResponse<List<MaintenanceConflictResponse>>> PreviewMaintenanceAsync(
        PreviewMaintenanceRequest request) =>
        SendAsync<List<MaintenanceConflictResponse>>(HttpMethod.Post, "api/v1/maintenance/conflicts", request);

    public virtual Task<InventoryApiResponse<CreateTaxonomyResponse>> CreatePresetAsync(CreateTaxonomyPresetRequest request) =>
        SendAsync<CreateTaxonomyResponse>(HttpMethod.Post, "api/v1/taxonomy/presets", request);

    public virtual Task<InventoryApiResponse<CreateTaxonomyResponse>> CreateOptionAsync(Guid presetId, CreateTaxonomyOptionRequest request) =>
        SendAsync<CreateTaxonomyResponse>(HttpMethod.Post, $"api/v1/taxonomy/presets/{presetId}/options", request);

    public virtual Task<InventoryApiResponse<bool>> ActivatePresetAsync(Guid presetId) =>
        SendWithoutContentAsync($"api/v1/taxonomy/presets/{presetId}/activate", new { });

    public virtual Task<InventoryApiResponse<bool>> SetTagsAsync(Guid id, uint version, IReadOnlyList<Guid> optionIds) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/tags", new SetNodeTagsRequest(version, optionIds));

    public virtual async Task<InventoryApiResponse<InventoryNodeView>> GetAsync(Guid id)
    {
        var response = await SendAsync<JsonElement>(HttpMethod.Get, $"api/v1/nodes/{id}", null);
        if (!response.IsSuccess) return new(response.StatusCode, null, response.Detail);
        var element = response.Value;
        if (element.TryGetProperty("orgUnitId", out _))
            return new(response.StatusCode, new(null, element.Deserialize<NodeDetailsResponse>(JsonOptions)
                ?? throw new JsonException("Missing node details.")), null);
        return new(response.StatusCode, new(element.Deserialize<NodeReferenceResponse>(JsonOptions)
            ?? throw new JsonException("Missing node reference."), null), null);
    }

    public virtual Task<InventoryApiResponse<CreateNodeResponse>> CreateAsync(CreateNodeRequest request) =>
        SendAsync<CreateNodeResponse>(HttpMethod.Post, "api/v1/nodes", request);

    public virtual Task<InventoryApiResponse<InventoryImportResponse>> ValidateImportAsync(string csv) =>
        SendAsync<InventoryImportResponse>(HttpMethod.Post, "api/v1/nodes/import/validate", new InventoryImportRequest(csv));

    public virtual Task<InventoryApiResponse<InventoryImportResponse>> ImportAsync(string csv, IReadOnlyList<string> confirmedOrgUnits) =>
        SendAsync<InventoryImportResponse>(HttpMethod.Post, "api/v1/nodes/import", new InventoryImportRequest(csv, confirmedOrgUnits));

    public virtual Task<InventoryApiResponse<bool>> UpdateAsync(Guid id, UpdateNodeRequest request) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/edit", request);

    public Task<InventoryApiResponse<bool>> ApproveNodeAsync(Guid id, uint version) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/approve", new NodeActionRequest(version));

    public Task<InventoryApiResponse<bool>> DeleteNodeAsync(Guid id, uint version) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/delete", new NodeActionRequest(version));

    public virtual Task<InventoryApiResponse<bool>> RetireAsync(Guid id, uint version) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/retire", new RetireNodeRequest(version));

    public virtual Task<InventoryApiResponse<bool>> UpdateProfileAsync(Guid id, uint version, NodeProfileResponse profile) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/profile", new UpdateProfileRequest(version, profile));

    public virtual Task<InventoryApiResponse<bool>> SetVisibilityAsync(Guid id, short visibility, uint version) =>
        SendWithoutContentAsync($"api/v1/nodes/{id}/visibility", new SetNodeVisibilityRequest(visibility, version));

    private async Task<InventoryApiResponse<T>> SendAsync<T>(HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            return new(response.StatusCode, default, await ReadProblemAsync(response));
        var value = await response.Content.ReadFromJsonAsync<T>()
            ?? throw new JsonException("The inventory API returned an empty response.");
        return new(response.StatusCode, value, null);
    }

    private async Task<InventoryApiResponse<bool>> SendWithoutContentAsync(string path, object body)
    {
        using var response = await http.PostAsJsonAsync(path, body);
        return new(response.StatusCode, response.IsSuccessStatusCode,
            response.IsSuccessStatusCode ? null : await ReadProblemAsync(response));
    }

    private async Task<InventoryApiResponse<bool>> SendDeleteAsync(string path)
    {
        using var response = await http.DeleteAsync(path);
        return new(response.StatusCode, response.IsSuccessStatusCode,
            response.IsSuccessStatusCode ? null : await ReadProblemAsync(response));
    }

    private static async Task<string?> ReadProblemAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json") return null;
        return (await response.Content.ReadFromJsonAsync<Problem>())?.Detail;
    }

    private sealed record Problem(string? Detail);
}
