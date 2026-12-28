using Accord.Api.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/public-status")]
public sealed class PublicStatusController(PublicStatusSnapshotService status) : ControllerBase
{
    [HttpGet("preview")]
    public async Task<IActionResult> Preview(CancellationToken cancellationToken) =>
        Ok(await status.ExportAsync(cancellationToken));
}
