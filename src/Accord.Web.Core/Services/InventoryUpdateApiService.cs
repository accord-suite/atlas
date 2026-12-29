using System.Net;
using System.Net.Http.Json;
using Accord.Shared.Inventory;

namespace Accord.Web.Core.Services;

public class InventoryUpdateApiService(HttpClient http)
{
    public virtual async Task<DemoApiResponse<InventoryUpdateStatus>> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync("api/system/update/status", cancellationToken);
        return new(response.StatusCode,
            response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<InventoryUpdateStatus>(cancellationToken) : null,
            response.IsSuccessStatusCode ? null : "Could not check the database update status.");
    }

    public virtual async Task<DemoApiResponse<InventoryUpdateDetails>> GetDetailsAsync()
    {
        using var response = await http.GetAsync("api/system/update");
        return new(response.StatusCode,
            response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<InventoryUpdateDetails>() : null,
            response.IsSuccessStatusCode ? null : "Could not load update details.");
    }

    public virtual async Task<DemoApiResponse<bool>> UpdateAsync(bool backupConfirmed)
    {
        using var response = await http.PostAsJsonAsync("api/system/update", new InventoryUpdateRequest(backupConfirmed));
        var problem = !response.IsSuccessStatusCode &&
            response.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json"
            ? await response.Content.ReadFromJsonAsync<UpdateProblem>() : null;
        return new(response.StatusCode, response.StatusCode == HttpStatusCode.NoContent,
            problem?.Detail ?? (response.IsSuccessStatusCode ? null : "The update failed. Check the server logs."));
    }

    private sealed record UpdateProblem(string? Detail);
}
