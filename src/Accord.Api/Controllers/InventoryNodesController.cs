using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/nodes")]
public class InventoryNodesController(InventoryNodeService nodes, InventoryGraphService graph, InventoryImportService imports) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await nodes.ListAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("mine")]
    public async Task<IActionResult> ListOwned(CancellationToken cancellationToken)
    {
        var result = await nodes.ListOwnedAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("inventory")]
    public async Task<IActionResult> ListInventory(CancellationToken cancellationToken)
    {
        var result = await nodes.ListInventoryAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("operational")]
    public async Task<IActionResult> ListOperational(CancellationToken cancellationToken)
    {
        var result = await nodes.ListOperationalAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result.Select(ToOperationalResponse).ToArray());
    }

    private static object ToOperationalResponse(OperationalNodeResponse node) =>
        node.DirectStatus is null
            ? new NodeReferenceResponse(node.Id, node.Name, node.NodeKind, node.EffectiveStatus)
            : node;

    [HttpGet("directory")]
    public async Task<IActionResult> ListDirectory(CancellationToken cancellationToken)
    {
        var result = await nodes.ListDirectoryAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("dependency-map")]
    public async Task<IActionResult> DependencyMap(CancellationToken cancellationToken)
    {
        var result = await graph.GetMapAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("dependency-map/page")]
    public async Task<IActionResult> DependencyMapPage(string? kind, Guid? after, CancellationToken cancellationToken)
    {
        if (kind is not ("nodes" or "relationships")) return BadRequest("Select nodes or relationships.");
        var result = await graph.GetMapPageAsync(User, kind == "relationships", after, cancellationToken);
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

    [HttpGet("{id:guid}/dependencies")]
    public async Task<IActionResult> Dependencies(Guid id, CancellationToken cancellationToken)
    {
        var result = await graph.ListForNodeAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{id:guid}/status-page")]
    public async Task<IActionResult> StatusPage(Guid id, CancellationToken cancellationToken)
    {
        var result = await graph.GetComponentStatusAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{id:guid}/dependencies")]
    public async Task<IActionResult> CreateDependency(
        Guid id, [FromBody] CreateDependencyRequest request, CancellationToken cancellationToken)
    {
        var result = await graph.CreateAsync(User, id, request, cancellationToken);
        if (result.Code == InventoryResultCode.Success && result.Id is Guid edgeId)
            return CreatedAtAction(nameof(Dependencies), new { id }, new CreateDependencyResponse(edgeId));
        return Map(result);
    }

    [HttpPost("{id:guid}/dependencies/{edgeId:guid}/edit")]
    public async Task<IActionResult> UpdateDependency(
        Guid id, Guid edgeId, [FromBody] UpdateDependencyRequest request, CancellationToken cancellationToken) =>
        Map(await graph.UpdateAsync(User, id, edgeId, request, cancellationToken));

    [HttpPost("{id:guid}/dependencies/{edgeId:guid}/approval")]
    public async Task<IActionResult> SetDependencyApproval(
        Guid id, Guid edgeId, [FromBody] UpdateDependencyApprovalRequest request, CancellationToken cancellationToken) =>
        Map(await graph.SetApprovalAsync(User, id, edgeId, request.ApprovalStatus, cancellationToken));

    [HttpPost("{id:guid}/dependencies/{edgeId:guid}/remove")]
    public async Task<IActionResult> RemoveDependency(Guid id, Guid edgeId, CancellationToken cancellationToken) =>
        Map(await graph.RemoveAsync(User, id, edgeId, cancellationToken));

    [HttpPost("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(
        Guid id, [FromBody] SetNodeStatusRequest request, CancellationToken cancellationToken)
    {
        if (request.Status is not null)
            return Conflict(new { detail = "Record an outage or maintenance instead of setting status manually." });
        return Map(await graph.SetStatusSourceAsync(User, id, "Manual", Guid.Empty, null, cancellationToken));
    }

    [HttpGet("{id:guid}/status-history")]
    public async Task<IActionResult> StatusHistory(Guid id, CancellationToken cancellationToken)
    {
        var result = await graph.GetStatusHistoryAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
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

    [HttpPost("import/validate")]
    [RequestSizeLimit(8_000_000)]
    public async Task<IActionResult> ValidateImport([FromBody] InventoryImportRequest request, CancellationToken cancellationToken)
    {
        var result = await imports.ValidateAsync(User, request, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("import")]
    [RequestSizeLimit(8_000_000)]
    public async Task<IActionResult> Import([FromBody] InventoryImportRequest request, CancellationToken cancellationToken)
    {
        var result = await imports.ImportAsync(User, request, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("{id:guid}/name")]
    public async Task<IActionResult> Rename(Guid id, [FromBody] RenameNodeRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.RenameAsync(User, id, request.Name, cancellationToken));

    [HttpPost("{id:guid}/edit")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateNodeRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.UpdateAsync(User, id, request, cancellationToken));

    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = "SystemAdmin,ITAnalyst")]
    public async Task<IActionResult> Approve(Guid id, [FromBody] NodeActionRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.ApproveAsync(User, id, request.RowVersion, cancellationToken));

    [HttpPost("{id:guid}/delete")]
    [Authorize(Roles = "SystemAdmin,ITAnalyst")]
    public async Task<IActionResult> Delete(Guid id, [FromBody] NodeActionRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.DeleteAsync(User, id, request.RowVersion, cancellationToken));

    [HttpPost("{id:guid}/retire")]
    public async Task<IActionResult> Retire(Guid id, [FromBody] RetireNodeRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.RetireAsync(User, id, request, cancellationToken));

    [HttpPost("{id:guid}/visibility")]
    public async Task<IActionResult> SetVisibility(Guid id, [FromBody] SetNodeVisibilityRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.SetVisibilityAsync(User, id, request.VisibilityTier, cancellationToken, request.RowVersion));

    [HttpGet("{id:guid}/groups")]
    public async Task<IActionResult> ListGroupAccess(Guid id, CancellationToken cancellationToken)
    {
        var result = await nodes.ListGroupAccessAsync(User, id, cancellationToken);
        return result.Code switch
        {
            InventoryResultCode.Success => Ok(result.Groups),
            InventoryResultCode.Forbidden => Problem("Owner access is required.", statusCode: 403),
            InventoryResultCode.NotFound => NotFound(),
            _ => throw new InvalidOperationException("Unexpected group access result.")
        };
    }

    [HttpPost("{id:guid}/groups/{groupId:guid}")]
    public async Task<IActionResult> SetGroupAccess(Guid id, Guid groupId, [FromBody] SetNodeGroupAccessRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.SetGroupAccessAsync(User, id, groupId, request.AccessLevel, cancellationToken));

    [HttpPost("{id:guid}/groups/{groupId:guid}/checked")]
    public async Task<IActionResult> SetGroupAccessChecked(Guid id, Guid groupId, [FromBody] SetNodeGroupAccessCheckedRequest request, CancellationToken cancellationToken) =>
        Map(await nodes.SetGroupAccessAsync(User, id, groupId, request.AccessLevel, cancellationToken, request.ExpectedAccessLevel, true));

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
