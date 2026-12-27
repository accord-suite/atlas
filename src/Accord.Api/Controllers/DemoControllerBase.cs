using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Accord.Api.Controllers;

public abstract class DemoControllerBase : Controller
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!ModelState.IsValid)
            context.Result = StatusCode(Response.StatusCode == StatusCodes.Status200OK
                ? StatusCodes.Status400BadRequest : Response.StatusCode);
    }

    protected static IActionResult Http(IResult result) => new HttpResult(result);

    private sealed class HttpResult(IResult result) : IActionResult
    {
        public Task ExecuteResultAsync(ActionContext context) => result.ExecuteAsync(context.HttpContext);
    }
}
