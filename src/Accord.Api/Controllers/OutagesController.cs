using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/outages")]
public class OutagesController(InventoryIncidentService incidents) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await incidents.ListAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await incidents.GetAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    public async Task<IActionResult> Create([FromBody] CreateOutageRequest request, CancellationToken cancellationToken)
    {
        var result = await incidents.CreateAsync(User, request, cancellationToken);
        return result.Code == InventoryResultCode.Success && result.Id is Guid id
            ? CreatedAtAction(nameof(Get), new { id }, new { id })
            : Map(result);
    }

    [HttpPost("{id:guid}/edit")]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    public async Task<IActionResult> Update(
        Guid id, [FromBody] UpdateOutageRequest request, CancellationToken cancellationToken) =>
        Map(await incidents.UpdateAsync(User, id, request, cancellationToken));

    [HttpPost("{id:guid}/activate")]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken) =>
        Map(await incidents.ActivateAsync(User, id, cancellationToken));

    [HttpPost("{id:guid}/updates")]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    public async Task<IActionResult> AddUpdate(
        Guid id, [FromBody] AddOutageUpdateRequest request, CancellationToken cancellationToken) =>
        Map(await incidents.AddUpdateAsync(User, id, request.Message, cancellationToken));

    [HttpPost("{id:guid}/resolve")]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    public async Task<IActionResult> Resolve(
        Guid id, [FromBody] ResolveOutageRequest request, CancellationToken cancellationToken) =>
        Map(await incidents.ResolveAsync(User, id, request.RowVersion, cancellationToken));

    [HttpPost("{id:guid}/not-actually-affected/{nodeId:guid}")]
    public async Task<IActionResult> MarkNotActuallyAffected(
        Guid id, Guid nodeId, CancellationToken cancellationToken) =>
        Map(await incidents.MarkNotActuallyAffectedAsync(User, id, nodeId, cancellationToken));

    [HttpPost("{id:guid}/health-check-requests")]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin")]
    public async Task<IActionResult> CreateHealthChecks(
        Guid id, [FromBody] CreateOutageHealthChecksRequest request, CancellationToken cancellationToken) =>
        Map(await incidents.CreateHealthChecksAsync(User, id, request, cancellationToken));

    [HttpGet("{id:guid}/health-check-requests")]
    [Authorize(Roles = "SystemAdmin,IncidentAdmin,ServiceDesk")]
    public async Task<IActionResult> GetHealthChecks(Guid id, CancellationToken cancellationToken)
    {
        var result = await incidents.GetHealthChecksAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("health-check-requests/mine")]
    public async Task<IActionResult> MyHealthChecks(CancellationToken cancellationToken)
    {
        var result = await incidents.MyHealthChecksAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("health-check-requests/{requestId:guid}/response")]
    public async Task<IActionResult> SubmitHealthCheck(
        Guid requestId, [FromBody] SubmitOutageHealthCheckResponseRequest request,
        CancellationToken cancellationToken) =>
        Map(await incidents.SubmitHealthCheckAsync(User, requestId, request, cancellationToken));

    private IActionResult Map(InventoryResult result) => result.Code switch
    {
        InventoryResultCode.Success => result.Id is Guid id ? Ok(new { id }) : NoContent(),
        InventoryResultCode.Invalid => Problem(result.Error, statusCode: 400),
        InventoryResultCode.Forbidden => Problem(result.Error, statusCode: 403),
        InventoryResultCode.NotFound => NotFound(),
        InventoryResultCode.Conflict => Problem(result.Error, statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected incident result.")
    };
}

[ApiController]
[Authorize]
[Route("api/v1/maintenance")]
public class MaintenanceController(InventoryIncidentService incidents) : ControllerBase
{
    [HttpPost("conflicts")]
    public async Task<IActionResult> Preview(
        [FromBody] PreviewMaintenanceRequest request, CancellationToken cancellationToken)
    {
        var result = await incidents.PreviewMaintenanceAsync(User, request, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }
}
