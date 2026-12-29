using Accord.Api.Core.Services;
using Accord.Infrastructure.Inventory;
using Accord.Worker;
using Accord.Worker.Email;
using Accord.Worker.Notifications;
using Accord.Worker.PublicStatus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Inventory")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Inventory to an initialized inventory database.");
builder.Services.AddSingleton(new InventorySchemaCoordinator(connectionString));
var publicStatusOutputDirectory = PublicStatusOutputOptions.ResolveOutputDirectory(
    builder.Configuration["PublicStatus:OutputDirectory"], builder.Environment.ContentRootPath);
builder.Services.AddDbContextFactory<InventoryDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<InventoryMutationLock>();
builder.Services.AddScoped<NodeAuthorizationService>();
builder.Services.AddScoped<InventoryGraphService>();
builder.Services.AddScoped<InventoryAuditService>();
builder.Services.AddScoped<InventoryIncidentService>();
builder.Services.AddScoped<DispatchQueue>();
builder.Services.AddScoped<DispatchNotificationProcessor>();
builder.Services.AddScoped<PublicStatusSnapshotService>();
builder.Services.AddScoped<PublicStatusPublicationProcessor>();
builder.Services.AddScoped<DispatchRecordProcessor>();
builder.Services.AddSingleton(new PublicStatusOutputOptions(publicStatusOutputDirectory));
builder.Services.AddSingleton<PublicStatusHtmlRenderer>();
builder.Services.AddSingleton<IPublicStatusArtifactStore, AtomicFilePublicStatusArtifactStore>();
builder.Services.AddSingleton<IEmailDispatcher, SmtpEmailDispatcher>();
builder.Services.AddOptions<DispatchWorkerOptions>()
    .Bind(builder.Configuration.GetSection("DispatchWorker"))
    .Validate(options => options.IsValid, "Dispatch worker configuration is invalid.")
    .ValidateOnStart();
builder.Services.AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection("Smtp"))
    .Validate(options => options.IsValid, "SMTP configuration is invalid.")
    .ValidateOnStart();
builder.Services.AddOptions<ScheduledOutageOptions>()
    .Bind(builder.Configuration.GetSection("ScheduledOutages"))
    .Validate(options => options.IsValid, "Scheduled outage worker configuration is invalid.")
    .ValidateOnStart();
builder.Services.AddHostedService<DispatchBackgroundService>();
builder.Services.AddHostedService<ScheduledOutageBackgroundService>();

await builder.Build().RunAsync();
