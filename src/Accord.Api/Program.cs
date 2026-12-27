using System.Net;
using System.Security.Claims;
using Accord.Api;
using Accord.Infrastructure;
using Accord.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("The demo host only runs in Development. Production authentication and authorization have not been implemented.");
}

builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 5187));
var connectionString = builder.Configuration.GetConnectionString("Demo")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Demo to a dedicated PostgreSQL demo database.");
builder.Services.AddDbContext<DemoDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<DemoState>();
builder.Services.AddScoped<DemoAuthorization>();
builder.Services.AddHealthChecks().AddCheck<DemoReadinessCheck>("demo-database", tags: ["ready"]);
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
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();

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
app.MapGet("/api/status/summary", (ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) => state.GetStatusAsync(user, cancellationToken)).RequireAuthorization();
app.MapPost("/api/demo/outage", (ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) => state.SetOutageAsync(true, user, cancellationToken))
    .RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));
app.MapPost("/api/demo/resolve", (ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) => state.SetOutageAsync(false, user, cancellationToken))
    .RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));
app.MapPost("/api/demo/incidents", async (CreateDemoIncidentRequest request, ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var error = await state.AddIncidentAsync(request, user.FindFirstValue(ClaimTypes.NameIdentifier)!, cancellationToken);
    return error is null ? Results.Ok(await state.GetStatusAsync(user, cancellationToken)) : Results.Problem(error, statusCode: 400);
}).RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));
app.MapPost("/api/demo/incidents/{id:guid}/resolve", async (Guid id, ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var result = await state.ResolveIncidentAsync(id, user.FindFirstValue(ClaimTypes.NameIdentifier)!, cancellationToken);
    return result switch
    {
        DemoIncidentResolution.Resolved => Results.Ok(await state.GetStatusAsync(user, cancellationToken)),
        DemoIncidentResolution.NotFound => Results.Problem("Incident not found.", statusCode: 404),
        DemoIncidentResolution.AlreadyResolved => Results.Problem("Incident is already resolved.", statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected incident resolution result.")
    };
}).RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));
app.MapGet("/api/demo/incidents/{id:guid}/updates", async (Guid id, ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var updates = await state.GetIncidentUpdatesAsync(id, user, cancellationToken);
    return updates is null ? Results.NotFound() : Results.Ok(updates);
}).RequireAuthorization();
app.MapPost("/api/demo/incidents/{id:guid}/updates", async (Guid id, CreateDemoIncidentUpdateRequest request,
    ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var result = await state.AddIncidentUpdateAsync(id, request.Message, user.FindFirstValue(ClaimTypes.NameIdentifier)!, cancellationToken);
    return result switch
    {
        DemoIncidentUpdateResult.Created => Results.NoContent(),
        DemoIncidentUpdateResult.Invalid => Results.Problem("An update of at most 2000 characters is required.", statusCode: 400),
        DemoIncidentUpdateResult.NotFound => Results.Problem("Incident not found.", statusCode: 404),
        DemoIncidentUpdateResult.AlreadyResolved => Results.Problem("Incident is already resolved.", statusCode: 409),
        _ => throw new InvalidOperationException("Unexpected incident update result.")
    };
}).RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "IncidentAdmin"));
app.MapPost("/api/demo/services", async (CreateDemoServiceRequest request, ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var error = await state.AddNodeAsync(request, user, cancellationToken);
    return error is null ? Results.Ok(await state.GetStatusAsync(user, cancellationToken)) : Results.Problem(error, statusCode: 400);
}).RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "FederatedPartner"));
app.MapPost("/api/demo/dependencies", async (CreateDemoEdgeRequest request, ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var result = await state.AddEdgeAsync(request, user, cancellationToken);
    return result.Error is null ? Results.Ok(await state.GetStatusAsync(user, cancellationToken))
        : Results.Problem(result.Error, statusCode: result.Forbidden ? 403 : 400);
}).RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "FederatedPartner"));
app.MapPost("/api/demo/services/{id:guid}/partner-access", async (Guid id, SetDemoGroupPermissionRequest request,
    ClaimsPrincipal user, DemoState state, CancellationToken cancellationToken) =>
{
    var result = await state.SetGroupPermissionAsync(id, request.AccessLevel, user, cancellationToken);
    return result switch
    {
        DemoPermissionResult.Updated => Results.Ok(await state.GetStatusAsync(user, cancellationToken)),
        DemoPermissionResult.Invalid => Results.Problem("Select a valid access level.", statusCode: 400),
        DemoPermissionResult.NotFound => Results.Problem("Service not found.", statusCode: 404),
        DemoPermissionResult.Forbidden => Results.Problem("Owner access is required.", statusCode: 403),
        _ => throw new InvalidOperationException("Unexpected permission result.")
    };
}).RequireAuthorization(policy => policy.RequireRole("SystemAdmin", "FederatedPartner"));

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();
