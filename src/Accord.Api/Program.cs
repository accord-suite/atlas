using System.Net;
using System.Security.Claims;
using Accord.Api;
using Accord.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("The demo host only runs in Development. Production authentication and authorization have not been implemented.");
}

builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 5187));
builder.Services.AddSingleton<DemoState>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "Accord.Demo";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Reject DNS rebinding and non-loopback clients even if hosting configuration changes.
app.Use(async (context, next) =>
{
    if (context.Connection.RemoteIpAddress is not { } address ||
        !IPAddress.IsLoopback(address) ||
        !string.Equals(context.Request.Host.Value, "127.0.0.1:5187", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    if (HttpMethods.IsPost(context.Request.Method) &&
        !string.Equals(context.Request.Headers.Origin.ToString(), "http://127.0.0.1:5187", StringComparison.Ordinal))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    await next();
});
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

var personas = new[]
{
    new DemoPersona("admin", "Demo System Administrator", "SystemAdmin"),
    new DemoPersona("incident", "Demo Incident Administrator", "IncidentAdmin"),
    new DemoPersona("desk", "Demo Service Desk", "ServiceDesk"),
    new DemoPersona("partner", "Demo Federated Partner", "FederatedPartner")
};

app.MapGet("/api/demo/personas", () => personas);
app.MapPost("/api/demo/session", async (SignInRequest request, HttpContext context) =>
{
    var persona = personas.FirstOrDefault(p => p.Id == request.PersonaId);
    if (persona is null)
    {
        return Results.BadRequest(new { message = "Select a valid demo persona." });
    }

    var identity = new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, persona.Id),
         new Claim(ClaimTypes.Name, persona.Name),
         new Claim(ClaimTypes.Role, persona.Role)],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Ok(new DemoSession(persona.Name, persona.Role));
});
app.MapGet("/api/demo/session", (ClaimsPrincipal user) =>
    new DemoSession(user.Identity!.Name!, user.FindFirstValue(ClaimTypes.Role)!)).RequireAuthorization();
app.MapPost("/api/demo/sign-out", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.NoContent();
}).RequireAuthorization();
app.MapGet("/api/status/summary", (DemoState state) => state.GetStatus()).RequireAuthorization();
app.MapPost("/api/demo/outage", (DemoState state) => state.SetOutage(true))
    .RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));
app.MapPost("/api/demo/resolve", (DemoState state) => state.SetOutage(false))
    .RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));

app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();
