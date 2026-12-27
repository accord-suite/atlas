using Accord.Api.Core.Services;
using Accord.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[Authorize]
[Route("api/demo/incidents")]
public class DemoIncidentsController(DemoIncidentService incidents) : DemoControllerBase
{
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDemoIncidentRequest request, CancellationToken cancellationToken)
    {
        var result = await incidents.CreateIncidentAsync(request, User, cancellationToken);
        return Http(result.Error is null ? Results.Ok(result.Status) : Results.Problem(result.Error, statusCode: 400));
    }

    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    [HttpPost("{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, CancellationToken cancellationToken)
    {
        var result = await incidents.ResolveAsync(id, User, cancellationToken);
        return Http(result.Result switch
        {
            DemoIncidentResolution.Resolved => Results.Ok(result.Status),
            DemoIncidentResolution.NotFound => Results.Problem("Incident not found.", statusCode: 404),
            DemoIncidentResolution.AlreadyResolved => Results.Problem("Incident is already resolved.", statusCode: 409),
            _ => throw new InvalidOperationException("Unexpected incident resolution result.")
        });
    }

    [HttpGet("{id:guid}/updates")]
    public async Task<IActionResult> Updates(Guid id, CancellationToken cancellationToken)
    {
        var updates = await incidents.GetIncidentUpdatesAsync(id, User, cancellationToken);
        return Http(updates is null ? Results.NotFound() : Results.Ok(updates));
    }

    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    [HttpPost("{id:guid}/updates")]
    public async Task<IActionResult> AddUpdate(Guid id, [FromBody] CreateDemoIncidentUpdateRequest request, CancellationToken cancellationToken)
    {
        var result = await incidents.CreateUpdateAsync(id, request.Message, User, cancellationToken);
        return Http(result switch
        {
            DemoIncidentUpdateResult.Created => Results.NoContent(),
            DemoIncidentUpdateResult.Invalid => Results.Problem("An update of at most 2000 characters is required.", statusCode: 400),
            DemoIncidentUpdateResult.NotFound => Results.Problem("Incident not found.", statusCode: 404),
            DemoIncidentUpdateResult.AlreadyResolved => Results.Problem("Incident is already resolved.", statusCode: 409),
            _ => throw new InvalidOperationException("Unexpected incident update result.")
        });
    }
}
