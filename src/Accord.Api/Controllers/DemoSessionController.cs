using System.Security.Claims;
using Accord.Api.Core.Services;
using Accord.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accord.Api.Controllers;

[Route("api/demo")]
public class DemoSessionController(DemoSessionService sessions) : DemoControllerBase
{
    [HttpGet("personas")]
    public IActionResult Personas() => Http(Results.Ok(sessions.GetPersonas()));

    [HttpPost("session")]
    public async Task<IActionResult> SignIn([FromBody] SignInRequest request)
    {
        var persona = sessions.FindPersona(request.PersonaId);
        if (persona is null) return Http(Results.BadRequest(new { message = "Select a valid demo persona." }));

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, persona.Id),
             new Claim(ClaimTypes.Name, persona.Name),
             new Claim(ClaimTypes.Role, persona.Role)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        return Http(Results.Ok(new DemoSession(persona.Name, persona.Role)));
    }

    [Authorize]
    [HttpGet("session")]
    public IActionResult Session() => Http(Results.Ok(sessions.GetSession(User)));

    [Authorize]
    [HttpPost("sign-out")]
    public async Task<IActionResult> SignOutSession()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Http(Results.NoContent());
    }
}
