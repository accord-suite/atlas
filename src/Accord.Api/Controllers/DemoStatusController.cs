using Accord.Api.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[Authorize]
public class DemoStatusController(DemoStatusService status) : DemoControllerBase
{
    [HttpGet("api/status/summary")]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken) =>
        Http(Results.Ok(await status.GetStatusAsync(User, cancellationToken)));

    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    [HttpPost("api/demo/outage")]
    public async Task<IActionResult> Outage(CancellationToken cancellationToken) =>
        Http(Results.Ok(await status.SetOutageAsync(true, User, cancellationToken)));

    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    [HttpPost("api/demo/resolve")]
    public async Task<IActionResult> Resolve(CancellationToken cancellationToken) =>
        Http(Results.Ok(await status.SetOutageAsync(false, User, cancellationToken)));
}
