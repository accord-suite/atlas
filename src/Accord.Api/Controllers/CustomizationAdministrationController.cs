using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/customization")]
public class CustomizationAdministrationController(CustomizationAdministrationService customization) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await customization.ListAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("fields")]
    public async Task<IActionResult> CreateField(SaveCustomFieldRequest request, CancellationToken cancellationToken) =>
        Map(await customization.SaveFieldAsync(User, null, request, cancellationToken));

    [HttpPost("fields/{id:guid}")]
    public async Task<IActionResult> EditField(Guid id, SaveCustomFieldRequest request, CancellationToken cancellationToken) =>
        Map(await customization.SaveFieldAsync(User, id, request, cancellationToken));

    [HttpPost("presets/{id:guid}")]
    public async Task<IActionResult> EditPreset(Guid id, EditTaxonomyPresetRequest request, CancellationToken cancellationToken) =>
        Map(await customization.EditPresetAsync(User, id, request, cancellationToken));

    [HttpPost("options/{id:guid}")]
    public async Task<IActionResult> EditOption(Guid id, EditTaxonomyOptionRequest request, CancellationToken cancellationToken) =>
        Map(await customization.EditOptionAsync(User, id, request, cancellationToken));

    [HttpPost("nodes/{id:guid}/values")]
    public async Task<IActionResult> SaveValues(Guid id, SetCustomFieldValuesRequest request, CancellationToken cancellationToken) =>
        Map(await customization.SaveValuesAsync(User, id, request, cancellationToken));

    private IActionResult Map(InventoryResult result) => result.Code switch
    {
        InventoryResultCode.Success when result.Id is Guid id => Ok(new CustomizationIdResponse(id)),
        InventoryResultCode.Invalid => Problem(result.Error, statusCode: 400),
        InventoryResultCode.Forbidden => Problem(result.Error, statusCode: 403),
        InventoryResultCode.NotFound => Problem(result.Error, statusCode: 404),
        InventoryResultCode.Conflict => Problem(result.Error, statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected customization result.")
    };
}
