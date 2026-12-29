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

    private async Task<DemoApiResponse<T>> SendAsync<T>(
        HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new(response.StatusCode, default, await ReadProblemAsync(response, cancellationToken));

        var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancellationToken)
            ?? throw new JsonException("The server returned an empty response.");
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
