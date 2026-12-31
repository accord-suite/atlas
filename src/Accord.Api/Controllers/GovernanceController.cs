using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController, Authorize, Route("api/v1/governance")]
public sealed class GovernanceController(GovernanceService governance) : ControllerBase
{
    [HttpGet("partners"), Authorize(Roles = "SystemAdmin,ITAnalyst")]
    public async Task<IActionResult> Dashboard(CancellationToken ct) =>
        await governance.DashboardAsync(User, ct) is { } result ? Ok(result) : Forbid();

    [HttpGet("campaigns")]
    public async Task<IActionResult> List(CancellationToken ct) =>
        await governance.ListAsync(User, ct) is { } result ? Ok(result) : Forbid();

    [HttpGet("campaigns/{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) =>
        await governance.DetailsAsync(User, id, ct) is { } result ? Ok(result) : NotFound();

    [HttpPost("campaigns"), Authorize(Roles = "SystemAdmin,ITAnalyst")]
    public async Task<IActionResult> Launch(StartCampaignRequest request, CancellationToken ct) =>
        Map(await governance.LaunchAsync(User, request, ct));

    [HttpPost("campaigns/{id:guid}/nodes/{nodeId:guid}")]
    public async Task<IActionResult> Respond(Guid id, Guid nodeId, AttestNodeRequest request, CancellationToken ct) =>
        Map(await governance.RespondAsync(User, id, nodeId, request, ct));

    private IActionResult Map(InventoryResult result) => result.Code switch
    {
        InventoryResultCode.Success when result.Id is Guid id => CreatedAtAction(nameof(Details), new { id }, new { id }),
        InventoryResultCode.Success => NoContent(),
        InventoryResultCode.Forbidden => Forbid(),
        InventoryResultCode.NotFound => NotFound(),
        InventoryResultCode.Invalid => Problem(result.Error, statusCode: 400),
        InventoryResultCode.Conflict => Problem(result.Error, statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected governance result.")
    };
}
