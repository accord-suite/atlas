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

    [HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken cancellationToken)
    {
        var result = await nodes.GetOptionsAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("{id:guid}/owner-options")]
    public async Task<IActionResult> OwnerOptions(Guid id, CancellationToken cancellationToken)
    {
        var result = await nodes.GetOwnerOptionsAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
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

    [HttpPost("{id:guid}/edit")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateNodeRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.UpdateAsync(User, id, request, cancellationToken));

    [HttpPost("{id:guid}/retire")]
    public async Task<IActionResult> Retire(Guid id, [FromBody] RetireNodeRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.RetireAsync(User, id, request, cancellationToken));

    [HttpPost("{id:guid}/visibility")]
    public async Task<IActionResult> SetVisibility(Guid id, [FromBody] SetNodeVisibilityRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.SetVisibilityAsync(User, id, request.VisibilityTier, cancellationToken, request.RowVersion));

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
        InventoryResultCode.Conflict => Problem(result.Error, statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected inventory result.")
    };
}
