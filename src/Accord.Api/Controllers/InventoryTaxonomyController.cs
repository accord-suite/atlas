using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public class InventoryTaxonomyController(InventoryTaxonomyService taxonomy, InventoryGraphService graph) : ControllerBase
{
    [HttpGet("taxonomy")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await taxonomy.ListAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("taxonomy/presets")]
    public async Task<IActionResult> CreatePreset([FromBody] CreateTaxonomyPresetRequest request, CancellationToken cancellationToken) =>
        MapCreated(await taxonomy.CreatePresetAsync(User, request, cancellationToken));

    [HttpPost("taxonomy/component-options")]
    public async Task<IActionResult> CreateComponentOption([FromBody] SaveComponentOptionRequest request, CancellationToken cancellationToken) =>
        MapCreated(await taxonomy.SaveComponentOptionAsync(User, null, request, cancellationToken));

    [HttpPost("taxonomy/component-options/{id:guid}")]
    public async Task<IActionResult> UpdateComponentOption(Guid id, [FromBody] SaveComponentOptionRequest request, CancellationToken cancellationToken) =>
        Map(await taxonomy.SaveComponentOptionAsync(User, id, request, cancellationToken));

    [HttpPost("taxonomy/hosting-rules/{enabled:bool}")]
    public async Task<IActionResult> SetHostingRule(bool enabled, [FromBody] HostingTypeRuleResponse request, CancellationToken cancellationToken) =>
        Map(await taxonomy.SetHostingRuleAsync(User, request, enabled, cancellationToken));

    [HttpGet("taxonomy/hosting-defaults/candidates")]
    public async Task<IActionResult> HostingDefaultCandidates(CancellationToken cancellationToken)
    {
        var result = await graph.ListHostingDefaultCandidatesAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("taxonomy/hosting-defaults/apply")]
    public async Task<IActionResult> ApplyHostingDefaults([FromBody] ApplyHostingDefaultsRequest request, CancellationToken cancellationToken) =>
        Map(await graph.ApplyHostingDefaultsAsync(User, request, cancellationToken));

    [HttpPost("taxonomy/presets/{id:guid}/activate")]
    public async Task<IActionResult> ActivatePreset(Guid id, CancellationToken cancellationToken) =>
        Map(await taxonomy.ActivatePresetAsync(User, id, cancellationToken));

    [HttpPost("taxonomy/presets/{id:guid}/options")]
    public async Task<IActionResult> CreateOption(Guid id, [FromBody] CreateTaxonomyOptionRequest request, CancellationToken cancellationToken) =>
        MapCreated(await taxonomy.CreateOptionAsync(User, id, request, cancellationToken));

    [HttpPost("nodes/{id:guid}/tags")]
    public async Task<IActionResult> SetTags(Guid id, [FromBody] SetNodeTagsRequest request, CancellationToken cancellationToken) =>
        Map(await taxonomy.SetTagsAsync(User, id, request, cancellationToken));

    private IActionResult MapCreated(InventoryResult result) =>
        result.Code == InventoryResultCode.Success && result.Id is Guid id
            ? CreatedAtAction(nameof(List), new { }, new { id }) : Map(result);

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
