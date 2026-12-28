using System.Data;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public sealed class PublicStatusSnapshotService(InventoryDbContext db)
{
    public async Task<PublicStatusPreviewResponse> ExportAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var nodes = await db.Nodes.AsNoTracking()
            .Where(node => node.VisibilityTier == VisibilityTier.Public &&
                           node.Environment == EnvironmentType.Prod &&
                           node.LifecycleStage == LifecycleStage.Active &&
                           node.PublicDisplayName != null && node.PublicDisplayName != "")
            .OrderBy(node => node.PublicDisplayName)
            .ThenBy(node => node.Id)
            .Select(node => new { node.Id, Name = node.PublicDisplayName! })
            .ToListAsync(cancellationToken);
        var nodeIds = nodes.Select(node => node.Id).ToArray();
        var statuses = nodeIds.Length == 0
            ? new Dictionary<Guid, HealthStatus>()
            : await db.NodeStatuses.AsNoTracking()
                .Where(status => status.IsEffective && status.EffectiveTo == null && nodeIds.Contains(status.NodeId))
                .ToDictionaryAsync(status => status.NodeId, status => status.Status, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(DateTimeOffset.UtcNow, nodes.Select(node => new PublicStatusServiceResponse(
            node.Name, statuses.GetValueOrDefault(node.Id, HealthStatus.Healthy).ToString())).ToArray());
    }
}
