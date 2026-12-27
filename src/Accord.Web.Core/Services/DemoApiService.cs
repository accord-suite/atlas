using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Accord.Shared;

namespace Accord.Web.Core.Services;

public sealed record DemoApiResponse<T>(HttpStatusCode StatusCode, T? Value, string? Detail)
{
    public bool IsSuccess => (int)StatusCode is >= 200 and < 300;
}

public class DemoApiService(HttpClient http)
{
    public virtual Task<DemoApiResponse<List<DemoPersona>>> GetPersonasAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<DemoPersona>>(HttpMethod.Get, "api/demo/personas", null, cancellationToken);

    public virtual Task<DemoApiResponse<DemoSession>> GetSessionAsync(CancellationToken cancellationToken = default) =>
        SendAsync<DemoSession>(HttpMethod.Get, "api/demo/session", null, cancellationToken);

    public virtual Task<DemoApiResponse<DemoSession>> SignInAsync(string personaId, CancellationToken cancellationToken = default) =>
        SendAsync<DemoSession>(HttpMethod.Post, "api/demo/session", new SignInRequest(personaId), cancellationToken);

    public virtual Task<DemoApiResponse<bool>> SignOutAsync(CancellationToken cancellationToken = default) =>
        SendWithoutContentAsync(HttpMethod.Post, "api/demo/sign-out", null, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> GetStatusAsync(CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Get, "api/status/summary", null, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> SetOutageAsync(bool active, CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Post, active ? "api/demo/outage" : "api/demo/resolve", null, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> AddServiceAsync(CreateDemoServiceRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Post, "api/demo/services", request, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> AddEdgeAsync(CreateDemoEdgeRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Post, "api/demo/dependencies", request, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> SetPermissionAsync(Guid nodeId, SetDemoGroupPermissionRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Post, $"api/demo/services/{nodeId}/partner-access", request, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> AddIncidentAsync(CreateDemoIncidentRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Post, "api/demo/incidents", request, cancellationToken);

    public virtual Task<DemoApiResponse<DemoStatus>> ResolveIncidentAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<DemoStatus>(HttpMethod.Post, $"api/demo/incidents/{id}/resolve", new { }, cancellationToken);

    public virtual Task<DemoApiResponse<List<DemoIncidentUpdateResponse>>> GetTimelineAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<List<DemoIncidentUpdateResponse>>(HttpMethod.Get, $"api/demo/incidents/{id}/updates", null, cancellationToken);

    public virtual Task<DemoApiResponse<bool>> AddTimelineUpdateAsync(Guid id, CreateDemoIncidentUpdateRequest request, CancellationToken cancellationToken = default) =>
        SendWithoutContentAsync(HttpMethod.Post, $"api/demo/incidents/{id}/updates", request, cancellationToken);

    private async Task<DemoApiResponse<T>> SendAsync<T>(
        HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new(response.StatusCode, default, await ReadProblemAsync(response, cancellationToken));

        var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
            ?? throw new JsonException("The demo server returned an empty response.");
        return new(response.StatusCode, value, null);
    }

    private async Task<DemoApiResponse<bool>> SendWithoutContentAsync(
        HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, cancellationToken);
        return new(response.StatusCode, response.IsSuccessStatusCode,
            response.IsSuccessStatusCode ? null : await ReadProblemAsync(response, cancellationToken));
    }

    private static async Task<string?> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json") return null;
        var problem = await response.Content.ReadFromJsonAsync<DemoProblem>(cancellationToken: cancellationToken);
        return problem?.Detail;
    }

    private sealed record DemoProblem(string? Detail);
}
