using System.Net.Http.Json;
using Accord.Shared.Inventory;

namespace Accord.Web.Core.Services;

public class PublicStatusApiService(HttpClient http)
{
    public async Task<InventoryApiResponse<PublicStatusPreviewResponse>> GetPreviewAsync()
    {
        using var response = await http.GetAsync("api/public-status/preview");
        var detail = response.IsSuccessStatusCode
            ? null
            : await response.Content.ReadAsStringAsync();
        var value = response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<PublicStatusPreviewResponse>()
                ?? throw new InvalidDataException("The public status preview response was empty.")
            : null;
        return new(response.StatusCode, value, detail);
    }
}
