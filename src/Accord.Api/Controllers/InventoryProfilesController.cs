using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1")]
public class InventoryProfilesController(InventoryProfileService profiles) : ControllerBase
{
    [HttpGet("vendors")]
    public async Task<IActionResult> Vendors(CancellationToken cancellationToken)
    {
        var result = await profiles.ListVendorsAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("vendors/{id:guid}")]
    public async Task<IActionResult> Vendor(Guid id, CancellationToken cancellationToken)
    {
        var result = await profiles.GetVendorAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("vendors/{id:guid}/details")]
    public async Task<IActionResult> VendorDetails(Guid id, CancellationToken cancellationToken)
    {
        var result = await profiles.GetVendorDetailsAsync(User, id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("vendors")]
    public async Task<IActionResult> CreateVendor([FromBody] CreateVendorRequest request, CancellationToken cancellationToken)
    {
        var result = await profiles.CreateVendorAsync(User, request, cancellationToken);
        if (result.Code == InventoryResultCode.Success && result.Id is Guid id)
            return CreatedAtAction(nameof(Vendor), new { id }, new CreateVendorResponse(id));
        return Map(result);
    }

    [HttpPost("vendors/{id:guid}/edit")]
    public async Task<IActionResult> UpdateVendor(Guid id, [FromBody] UpdateVendorRequest request, CancellationToken cancellationToken) =>
        Map(await profiles.UpdateVendorAsync(User, id, request, cancellationToken));

    [HttpPost("nodes/{id:guid}/profile")]
    public async Task<IActionResult> UpdateProfile(Guid id, [FromBody] UpdateProfileRequest request, CancellationToken cancellationToken) =>
        Map(await profiles.UpdateAsync(User, id, request, cancellationToken));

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
