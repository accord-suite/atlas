using Accord.Api.Core.Services;
using Accord.Shared.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/org-unit-administration")]
public class OrgUnitAdministrationController(OrgUnitAdministrationService administration) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await administration.ListAsync(User, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPost("org-units")]
    public async Task<IActionResult> CreateOrgUnit(SaveOrgUnitRequest request, CancellationToken cancellationToken) =>
        Map(await administration.SaveOrgUnitAsync(User, null, request, cancellationToken));

    [HttpPost("org-units/{id:guid}")]
    public async Task<IActionResult> EditOrgUnit(Guid id, SaveOrgUnitRequest request, CancellationToken cancellationToken) =>
        Map(await administration.SaveOrgUnitAsync(User, id, request, cancellationToken));

    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup(SaveGroupRequest request, CancellationToken cancellationToken) =>
        Map(await administration.SaveGroupAsync(User, null, request, cancellationToken));

    [HttpPost("groups/{id:guid}")]
    public async Task<IActionResult> EditGroup(Guid id, SaveGroupRequest request, CancellationToken cancellationToken) =>
        Map(await administration.SaveGroupAsync(User, id, request, cancellationToken));

    [HttpPost("org-units/{id:guid}/delete")]
    public async Task<IActionResult> DeleteOrgUnit(Guid id, CancellationToken cancellationToken) =>
        Map(await administration.DeleteOrgUnitAsync(User, id, cancellationToken));

    [HttpPost("groups/{id:guid}/delete")]
    public async Task<IActionResult> DeleteGroup(Guid id, CancellationToken cancellationToken) =>
        Map(await administration.DeleteGroupAsync(User, id, cancellationToken));

    [HttpPost("users")]
    public async Task<IActionResult> CreateUser(SaveAdminUserRequest request, CancellationToken cancellationToken) =>
        Map(await administration.SaveUserAsync(User, null, request, cancellationToken));

    [HttpPost("users/{id:guid}")]
    public async Task<IActionResult> EditUser(Guid id, SaveAdminUserRequest request, CancellationToken cancellationToken) =>
        Map(await administration.SaveUserAsync(User, id, request, cancellationToken));

    private IActionResult Map(InventoryResult result) => result.Code switch
    {
        InventoryResultCode.Success when result.Id is Guid id => Ok(new OrgUnitAdministrationIdResponse(id)),
        InventoryResultCode.Invalid => Problem(result.Error, statusCode: 400),
        InventoryResultCode.Forbidden => Problem(result.Error, statusCode: 403),
        InventoryResultCode.NotFound => Problem(result.Error, statusCode: 404),
        InventoryResultCode.Conflict => Problem(result.Error, statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected org unit administration result.")
    };
}
