using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/nodes")]
public class InventoryNodesController(InventoryNodeService nodes) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await nodes.ListAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await nodes.GetAsync(User, id, cancellationToken);
        if (result?.Reference is not null) return Ok(result.Reference);
        if (result?.Details is not null) return Ok(result.Details);
        return NotFound();
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateNodeRequest request, CancellationToken cancellationToken)
    {
        var result = await nodes.CreateAsync(User, request, cancellationToken);
        if (result.Code == InventoryResultCode.Success && result.Id is Guid id)
            return CreatedAtAction(nameof(Get), new { id }, new CreateNodeResponse(id));
        return Map(result);
    }

    [HttpPost("{id:guid}/name")]
    public async Task<IActionResult> Rename(Guid id, [FromBody] RenameNodeRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.RenameAsync(User, id, request.Name, cancellationToken));

    [HttpPost("{id:guid}/visibility")]
    public async Task<IActionResult> SetVisibility(Guid id, [FromBody] SetNodeVisibilityRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.SetVisibilityAsync(User, id, request.VisibilityTier, cancellationToken));

    [HttpPost("{id:guid}/groups/{groupId:guid}")]
    public async Task<IActionResult> SetGroupAccess(Guid id, Guid groupId, [FromBody] SetNodeGroupAccessRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.SetGroupAccessAsync(User, id, groupId, request.AccessLevel, cancellationToken));

    [HttpPost("{id:guid}/groups/{groupId:guid}/remove")]
    public async Task<IActionResult> RemoveGroupAccess(Guid id, Guid groupId, CancellationToken cancellationToken) =>
        Map(await nodes.SetGroupAccessAsync(User, id, groupId, null, cancellationToken));

    private IActionResult Map(InventoryResult result) => result.Code switch
    {
        InventoryResultCode.Success => NoContent(),
        InventoryResultCode.Invalid => Problem(result.Error, statusCode: 400),
        InventoryResultCode.Forbidden => Problem(result.Error, statusCode: 403),
        InventoryResultCode.NotFound => NotFound(),
        _ => throw new InvalidOperationException("Unexpected inventory result.")
    };
}
