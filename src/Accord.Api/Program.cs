using System.Net;
using Accord.Api;
using Accord.Api.Controllers;
using Accord.Api.Core.Services;
using Accord.Infrastructure;
using Accord.Infrastructure.Inventory;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (!string.IsNullOrWhiteSpace(builder.Configuration["PublicStatus:OutputDirectory"]))
{
    _ = PublicStatusOutputOptions.ResolveOutputDirectory(
        builder.Configuration["PublicStatus:OutputDirectory"],
        builder.Environment.ContentRootPath,
        builder.Environment.WebRootPath);
}

if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("The demo host only runs in Development. Production authentication and authorization have not been implemented.");
}

builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 5187));
var connectionString = builder.Configuration.GetConnectionString("Demo")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Demo to a dedicated PostgreSQL demo database.");
builder.Services.AddDbContext<DemoDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<InventoryDbContext>(options => options.UseNpgsql(
    builder.Configuration.GetConnectionString("Inventory")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Inventory to an initialized inventory database.")));
builder.Services.AddScoped<DemoAuthorization>();
builder.Services.AddScoped<DemoMutationLock>();
builder.Services.AddScoped<DemoStatusService>();
builder.Services.AddScoped<DemoGraphService>();
builder.Services.AddScoped<DemoIncidentService>();
builder.Services.AddScoped<DemoSessionService>();
builder.Services.AddScoped<NodeAuthorizationService>();
builder.Services.AddScoped<InventoryAuditService>();
builder.Services.AddScoped<InventoryProfileService>();
builder.Services.AddScoped<InventoryTaxonomyService>();
builder.Services.AddScoped<InventoryMutationLock>();
builder.Services.AddScoped<InventoryGraphService>();
builder.Services.AddScoped<InventoryIncidentService>();
builder.Services.AddScoped<InventoryNotificationPreferenceService>();
builder.Services.AddScoped<InventoryNodeService>();
builder.Services.AddScoped<InventoryImportService>();
builder.Services.AddScoped<PublicStatusSnapshotService>();
builder.Services.AddScoped<GroupMembershipService>();
builder.Services.AddControllers(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    options.ModelBinderProviders.Insert(0, new DemoJsonBodyBinderProvider());
});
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

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();
