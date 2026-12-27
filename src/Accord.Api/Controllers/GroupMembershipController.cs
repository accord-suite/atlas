using Accord.Api.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/groups/{groupId:guid}/members")]
public class GroupMembershipController(GroupMembershipService memberships) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid groupId, CancellationToken cancellationToken)
    {
        var result = await memberships.GetMembersAsync(User, groupId, cancellationToken);
        return result.Code switch
        {
            InventoryResultCode.Success => Ok(result.UserIds),
            InventoryResultCode.Forbidden => Forbid(),
            InventoryResultCode.NotFound => NotFound(),
            _ => throw new InvalidOperationException("Unexpected membership result.")
        };
    }

    [HttpPost("{userId:guid}")]
    public async Task<IActionResult> Add(Guid groupId, Guid userId, CancellationToken cancellationToken) =>
        Map(await memberships.SetMembershipAsync(User, groupId, userId, true, cancellationToken));

    [HttpPost("{userId:guid}/remove")]
    public async Task<IActionResult> Remove(Guid groupId, Guid userId, CancellationToken cancellationToken) =>
        Map(await memberships.SetMembershipAsync(User, groupId, userId, false, cancellationToken));

    private IActionResult Map(InventoryResult result) => result.Code switch
    {
        InventoryResultCode.Success => NoContent(),
        InventoryResultCode.Forbidden => Problem(result.Error, statusCode: 403),
        InventoryResultCode.NotFound => NotFound(),
        _ => throw new InvalidOperationException("Unexpected membership result.")
    };
}
