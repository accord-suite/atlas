using Accord.Api.Core.Services;
using Accord.Infrastructure.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Worker.PublicStatus;

public sealed class PublicStatusPublicationProcessor(
    InventoryDbContext db,
    PublicStatusSnapshotService exporter,
    PublicStatusHtmlRenderer renderer,
    IPublicStatusArtifactStore artifactStore)
{
    private const long PublicationLock = 617238204;

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        var lockAcquired = false;
        try
        {
            await AdvisoryLockAsync($"SELECT pg_advisory_lock({PublicationLock})", cancellationToken);
            lockAcquired = true;
            var snapshot = await exporter.ExportAsync(cancellationToken);
            var artifact = renderer.Render(snapshot);
            await artifactStore.WriteAsync(artifact, cancellationToken);
        }
        finally
        {
            try
            {
                if (lockAcquired)
                    await AdvisoryLockAsync($"SELECT pg_advisory_unlock({PublicationLock})", CancellationToken.None);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }

    private async Task AdvisoryLockAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
