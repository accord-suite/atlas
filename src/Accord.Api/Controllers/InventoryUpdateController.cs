using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Route("api/system/update")]
public class InventoryUpdateController(
    InventorySchemaCoordinator schemas, InventoryMigrationService migrations) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("status")]
    public async Task<InventoryUpdateStatus> Status(CancellationToken cancellationToken)
    {
        var status = await schemas.GetStatusAsync(cancellationToken);
        return new(status.State.ToString());
    }

    [Authorize(Roles = "SystemAdmin")]
    [HttpGet]
    public async Task<InventoryUpdateDetails> Details(CancellationToken cancellationToken)
    {
        var status = await schemas.GetStatusAsync(cancellationToken);
        return new(status.State.ToString(), migrations.IsEnabled, status.PendingMigrations);
    }

    [Authorize(Roles = "SystemAdmin")]
    [HttpPost]
    public async Task<IActionResult> Update(InventoryUpdateRequest? request, CancellationToken cancellationToken)
    {
        if (request?.BackupConfirmed != true)
            return BadRequest(new ProblemDetails { Detail = "Confirm that a database backup has been performed." });
        var result = await migrations.UpdateAsync(User.Identity?.Name ?? "unknown", cancellationToken);
        return result switch
        {
            InventoryUpdateResult.Success => NoContent(),
            InventoryUpdateResult.Disabled => Conflict(new ProblemDetails { Detail = "Database updates are not configured on this server." }),
            InventoryUpdateResult.InvalidTarget => Conflict(new ProblemDetails { Detail = "The migration connection must target the inventory database." }),
            InventoryUpdateResult.Busy => Conflict(new ProblemDetails { Detail = "Database operations are still in progress. Try again shortly." }),
            InventoryUpdateResult.Incompatible => Conflict(new ProblemDetails { Detail = "The database migration history is incompatible with this version of Accord." }),
            _ => StatusCode(500, new ProblemDetails { Detail = "The update failed. Check the server logs and database state before retrying." })
        };
    }
}
