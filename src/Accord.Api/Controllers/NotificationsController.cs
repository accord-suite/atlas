using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/notifications")]
public class NotificationsController(InventoryNotificationPreferenceService preferences) : ControllerBase
{
    [HttpGet("nodes/{nodeId:guid}/preferences")]
    public async Task<IActionResult> GetPreferences(Guid nodeId, CancellationToken cancellationToken)
    {
        var result = await preferences.GetAsync(User, nodeId, cancellationToken);
        return result.Code == InventoryResultCode.Success ? Ok(result.Preference) : Map(result.Code, result.Error);
    }

    [HttpPut("nodes/{nodeId:guid}/preferences")]
    public async Task<IActionResult> UpdatePreferences(
        Guid nodeId, [FromBody] UpdateNotificationPreferenceRequest request, CancellationToken cancellationToken)
    {
        var result = await preferences.UpdateAsync(User, nodeId, request, cancellationToken);
        return result.Code == InventoryResultCode.Success ? Ok(result.Preference) : Map(result.Code, result.Error);
    }

    [HttpPut("outages/{outageId:guid}/mute")]
    public async Task<IActionResult> MuteOutage(
        Guid outageId, [FromBody] MuteOutageNotificationsRequest request, CancellationToken cancellationToken)
    {
        var result = await preferences.MuteOutageAsync(User, outageId, request, cancellationToken);
        return result.Code == InventoryResultCode.Success
            ? Ok(new MuteOutageNotificationsResponse(outageId, result.MutedUntil))
            : Map(result.Code, result.Error);
    }

    [HttpGet("outages/{outageId:guid}/mute")]
    public async Task<IActionResult> GetOutageMute(Guid outageId, CancellationToken cancellationToken)
    {
        var result = await preferences.GetOutageMuteAsync(User, outageId, cancellationToken);
        return result.Code == InventoryResultCode.Success ? Ok(result.State) : Map(result.Code, result.Error);
    }

    [HttpDelete("outages/{outageId:guid}/mute")]
    public async Task<IActionResult> UnmuteOutage(Guid outageId, CancellationToken cancellationToken)
    {
        var result = await preferences.UnmuteOutageAsync(User, outageId, cancellationToken);
        return result.Code == InventoryResultCode.Success ? NoContent() : Map(result.Code, result.Error);
    }

    private IActionResult Map(InventoryResultCode code, string? error) => code switch
    {
        InventoryResultCode.Invalid => Problem(error, statusCode: StatusCodes.Status400BadRequest),
        InventoryResultCode.Forbidden => Problem(error, statusCode: StatusCodes.Status403Forbidden),
        InventoryResultCode.NotFound => NotFound(),
        _ => Problem("The notification preference request failed.", statusCode: StatusCodes.Status500InternalServerError)
    };
}
