using Accord.Api.Core.Services;
using Accord.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[Authorize(Roles = "SystemAdmin,FederatedPartner")]
[Route("api/demo")]
public class DemoGraphController(DemoGraphService graph) : DemoControllerBase
{
    [HttpPost("services")]
    public async Task<IActionResult> CreateService([FromBody] CreateDemoServiceRequest request, CancellationToken cancellationToken)
    {
        var result = await graph.CreateServiceAsync(request, User, cancellationToken);
        return Http(result.Error is null ? Results.Ok(result.Status) : Results.Problem(result.Error, statusCode: 400));
    }

    [HttpPost("dependencies")]
    public async Task<IActionResult> CreateDependency([FromBody] CreateDemoEdgeRequest request, CancellationToken cancellationToken)
    {
        var result = await graph.CreateDependencyAsync(request, User, cancellationToken);
        return Http(result.Error is null ? Results.Ok(result.Status)
            : Results.Problem(result.Error, statusCode: result.Forbidden ? 403 : 400));
    }

    [HttpPost("services/{id:guid}/partner-access")]
    public async Task<IActionResult> SetPartnerAccess(Guid id, [FromBody] SetDemoGroupPermissionRequest request, CancellationToken cancellationToken)
    {
        var result = await graph.UpdatePartnerAccessAsync(id, request.AccessLevel, User, cancellationToken);
        return Http(result.Result switch
        {
            DemoPermissionResult.Updated => Results.Ok(result.Status),
            DemoPermissionResult.Invalid => Results.Problem("Select a valid access level.", statusCode: 400),
            DemoPermissionResult.NotFound => Results.Problem("Service not found.", statusCode: 404),
            DemoPermissionResult.Forbidden => Results.Problem("Owner access is required.", statusCode: 403),
            _ => throw new InvalidOperationException("Unexpected permission result.")
        });
    }
}
