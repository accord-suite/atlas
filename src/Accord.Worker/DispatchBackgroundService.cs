using Accord.Api.Core.Services;
using Accord.Worker.PublicStatus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accord.Worker;

public sealed class DispatchBackgroundService(
    IServiceScopeFactory scopeFactory,
    InventorySchemaCoordinator schemas,
    IOptions<DispatchWorkerOptions> options,
    ILogger<DispatchBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var initialStatusRefreshQueued = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (status, lease) = await schemas.TryEnterAsync(stoppingToken);
                if (lease is null)
                {
                    logger.LogWarning("Dispatch is paused because inventory schema state is {State}.", status.State);
                    await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), stoppingToken);
                    continue;
                }
                var count = 0;
                await using (lease)
                {
                    using var scope = scopeFactory.CreateScope();
                    var queue = scope.ServiceProvider.GetRequiredService<DispatchQueue>();
                    if (!initialStatusRefreshQueued)
                    {
                        await queue.QueuePublicStatusRefreshAsync(stoppingToken);
                        initialStatusRefreshQueued = true;
                    }
                    var records = await queue.ClaimBatchAsync(
                        options.Value.BatchSize, stoppingToken, options.Value.MaxAttempts);
                    count = records.Count;
                    foreach (var record in records)
                    {
                        try
                        {
                            using var recordScope = scopeFactory.CreateScope();
                            var processor = recordScope.ServiceProvider.GetRequiredService<DispatchRecordProcessor>();
                            await processor.ProcessAsync(record, stoppingToken);
                            await queue.CompleteAsync(record.Id, stoppingToken);
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            logger.LogError(exception, "Dispatch record {DispatchRecordId} failed on attempt {AttemptCount}.",
                                record.Id, record.AttemptCount);
                            await queue.FailAsync(record, exception, options.Value, stoppingToken);
                        }
                    }
                }
                if (count == 0)
                    await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Dispatch worker iteration failed.");
                await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), stoppingToken);
            }
        }
    }
}
