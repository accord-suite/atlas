using Accord.Api.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accord.Worker;

public sealed class ScheduledOutageBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<ScheduledOutageOptions> options,
    ILogger<ScheduledOutageBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var incidents = scope.ServiceProvider.GetRequiredService<InventoryIncidentService>();
                await incidents.ProcessScheduledOutagesAsync(
                    options.Value.WorkerActorUserId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Scheduled outage processing failed.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
