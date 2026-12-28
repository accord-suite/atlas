using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Accord.Worker;

public sealed class DispatchQueue(IDbContextFactory<InventoryDbContext> contextFactory)
{
    public async Task QueuePublicStatusRefreshAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dispatch_control_records
                (id, event_type, aggregate_id, payload, deduplication_key, created_at)
            VALUES
                ({Guid.CreateVersion7()}, {"public-status.publish"}, {Guid.Empty},
                 {JsonSerializer.Serialize(new { reason = "worker-startup" })}::jsonb,
                 {"public-status"}, {DateTimeOffset.UtcNow})
            ON CONFLICT (deduplication_key)
                WHERE processing_status = 0 AND deduplication_key IS NOT NULL
            DO UPDATE SET
                aggregate_id = EXCLUDED.aggregate_id,
                payload = EXCLUDED.payload,
                created_at = EXCLUDED.created_at
            """, cancellationToken);
    }

    public async Task<IReadOnlyList<DispatchControlRecord>> ClaimBatchAsync(
        int batchSize, CancellationToken cancellationToken, int maxAttempts = 10)
    {
        if (batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));
        if (maxAttempts is < 1 or > 50) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await ReapExpiredLeasesAsync(db, maxAttempts, cancellationToken);
        var claimed = await db.DispatchControlRecords
            .FromSqlInterpolated($"""
                WITH candidates AS (
                    SELECT id
                    FROM dispatch_control_records
                    WHERE processing_status = {(short)DispatchProcessingStatus.Pending}
                        AND (next_attempt_at IS NULL OR next_attempt_at <= now())
                    ORDER BY created_at, id
                    FOR UPDATE SKIP LOCKED
                    LIMIT {batchSize}
                )
                UPDATE dispatch_control_records AS job
                SET processing_status = {(short)DispatchProcessingStatus.Processing},
                    attempt_count = job.attempt_count + 1,
                    processing_started_at = now()
                FROM candidates
                WHERE job.id = candidates.id
                RETURNING job.*
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return claimed;
    }

    public async Task<int> ReapExpiredLeasesAsync(int maxAttempts, CancellationToken cancellationToken)
    {
        if (maxAttempts is < 1 or > 50) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var reaped = await ReapExpiredLeasesAsync(db, maxAttempts, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return reaped;
    }

    private static Task<int> ReapExpiredLeasesAsync(
        InventoryDbContext db, int maxAttempts, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dispatch_control_records
            SET processing_status = CASE
                    WHEN attempt_count >= {maxAttempts} THEN {(short)DispatchProcessingStatus.DeadLetter}
                    ELSE {(short)DispatchProcessingStatus.Pending}
                END,
                next_attempt_at = CASE WHEN attempt_count >= {maxAttempts} THEN NULL ELSE now() END,
                processing_started_at = NULL,
                last_error = CASE
                    WHEN attempt_count >= {maxAttempts} THEN 'Worker lease expired after the final attempt.'
                    ELSE 'Recovered after worker lease expired.'
                END
            WHERE processing_status = {(short)DispatchProcessingStatus.Processing}
                AND processing_started_at < now() - interval '5 minutes'
            """, cancellationToken);

    public async Task CompleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var changed = await db.DispatchControlRecords
            .Where(record => record.Id == id && record.ProcessingStatus == DispatchProcessingStatus.Processing)
            .ExecuteUpdateAsync(update => update
                .SetProperty(record => record.ProcessingStatus, DispatchProcessingStatus.Completed)
                .SetProperty(record => record.CompletedAt, DateTimeOffset.UtcNow)
                .SetProperty(record => record.ProcessingStartedAt, (DateTimeOffset?)null)
                .SetProperty(record => record.LastError, (string?)null), cancellationToken);
        if (changed != 1) throw new InvalidOperationException($"Dispatch record {id} is not currently claimed.");
    }

    public async Task FailAsync(
        DispatchControlRecord record, Exception error, DispatchWorkerOptions options,
        CancellationToken cancellationToken)
    {
        var message = error.ToString();
        if (message.Length > 2000) message = message[..2000];
        var deadLetter = record.AttemptCount >= options.MaxAttempts;
        var exponent = Math.Min(Math.Max(record.AttemptCount - 1, 0), 30);
        var delaySeconds = Math.Min(
            options.MaxRetryDelaySeconds,
            options.BaseRetryDelaySeconds * Math.Pow(2, exponent));
        var retryAt = DateTimeOffset.UtcNow.AddSeconds(delaySeconds);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var changed = await db.DispatchControlRecords
            .Where(item => item.Id == record.Id && item.ProcessingStatus == DispatchProcessingStatus.Processing)
            .ExecuteUpdateAsync(update => update
                .SetProperty(item => item.ProcessingStatus, deadLetter
                    ? DispatchProcessingStatus.DeadLetter
                    : DispatchProcessingStatus.Pending)
                .SetProperty(item => item.NextAttemptAt, deadLetter ? (DateTimeOffset?)null : retryAt)
                .SetProperty(item => item.ProcessingStartedAt, (DateTimeOffset?)null)
                .SetProperty(item => item.LastError, message), cancellationToken);
        if (changed != 1) throw new InvalidOperationException($"Dispatch record {record.Id} is not currently claimed.");
    }
}
