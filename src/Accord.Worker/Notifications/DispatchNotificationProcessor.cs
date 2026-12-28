using System.Text.Json;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Worker.Email;
using Microsoft.EntityFrameworkCore;

namespace Accord.Worker.Notifications;

public sealed class DispatchNotificationProcessor(
    InventoryDbContext db,
    IEmailDispatcher emailDispatcher)
{
    public async Task ProcessAsync(DispatchControlRecord record, CancellationToken cancellationToken)
    {
        var payload = JsonDocument.Parse(record.Payload);
        var healthCheck = record.EventType is "health-check.requested" or "health-check.responded";
        var outageChange = record.EventType is "outage.created" or "outage.updated" or
            "outage.started" or "outage.resolved" or "outage.impact-corrected";
        if (!healthCheck && !outageChange)
            throw new InvalidOperationException($"Unsupported dispatch event type '{record.EventType}'.");

        var outage = await db.Outages.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == record.AggregateId, cancellationToken);
        if (outage is null)
            throw new InvalidOperationException($"Dispatch aggregate {record.AggregateId} is unavailable.");

        var nodeIds = healthCheck
            ? [ReadGuid(payload.RootElement, "nodeId")]
            : await db.OutageImpactSnapshots.AsNoTracking()
                .Where(snapshot => snapshot.OutageId == outage.Id && !snapshot.IsNotActuallyAffected)
                .Select(snapshot => snapshot.ImpactedNodeId).Distinct().ToListAsync(cancellationToken);
        if (nodeIds.Any(id => id == Guid.Empty))
            throw new InvalidOperationException($"Dispatch record {record.Id} has an invalid node identifier.");

        var candidateIds = await GetCandidateRecipientsAsync(
            nodeIds, healthCheck, cancellationToken);
        var users = await db.Users.AsNoTracking().Where(user => candidateIds.Contains(user.Id))
            .Select(user => new { user.Id, user.DisplayName, user.Email }).ToListAsync(cancellationToken);
        var mutedIds = healthCheck
            ? []
            : await db.OutageMutes.AsNoTracking().Where(mute => mute.OutageId == outage.Id &&
                    (mute.MutedUntil == null || mute.MutedUntil > DateTimeOffset.UtcNow))
                .Select(mute => mute.UserId).ToListAsync(cancellationToken);
        var messageDetails = await GetMessageDetailsAsync(record, outage, payload.RootElement, cancellationToken);

        foreach (var user in users.Where(user => !mutedIds.Contains(user.Id)))
        {
            var log = await db.NotificationLogs.SingleOrDefaultAsync(item =>
                item.DispatchControlRecordId == record.Id &&
                item.RecipientUserId == user.Id &&
                item.Channel == (short)NotificationChannel.Email, cancellationToken);
            if (log is { Status: NotificationDeliveryStatus.Sent or NotificationDeliveryStatus.Skipped })
                continue;
            if (log is null)
            {
                log = new NotificationLog
                {
                    DispatchControlRecordId = record.Id,
                    RecipientUserId = user.Id,
                    Channel = (short)NotificationChannel.Email,
                    Status = NotificationDeliveryStatus.Pending,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                db.NotificationLogs.Add(log);
            }

            if (string.IsNullOrWhiteSpace(user.Email))
            {
                log.Status = NotificationDeliveryStatus.Skipped;
                log.LastError = "Recipient has no registered email address.";
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            log.Status = NotificationDeliveryStatus.Pending;
            log.AttemptCount++;
            log.LastError = null;
            await db.SaveChangesAsync(cancellationToken);
            try
            {
                await emailDispatcher.SendAsync(new EmailMessage(
                    log.Id.ToString("N"),
                    user.Email,
                    messageDetails.Subject,
                    messageDetails.Body), cancellationToken);
                log.Status = NotificationDeliveryStatus.Sent;
                log.SentAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                var error = exception.ToString();
                log.Status = NotificationDeliveryStatus.Failed;
                log.LastError = error.Length <= 2000 ? error : error[..2000];
                await db.SaveChangesAsync(cancellationToken);
                throw;
            }
        }
    }

    private async Task<List<Guid>> GetCandidateRecipientsAsync(
        IReadOnlyCollection<Guid> nodeIds, bool healthCheck, CancellationToken cancellationToken)
    {
        var enabled = healthCheck
            ? db.NodeNotificationSubscriptions.Where(subscription =>
                nodeIds.Contains(subscription.NodeId) && subscription.HealthCheckEmailEnabled)
            : db.NodeNotificationSubscriptions.Where(subscription =>
                nodeIds.Contains(subscription.NodeId) && subscription.OutageEmailEnabled);
        var preferences = healthCheck
            ? db.NodeNotificationSubscriptions.Where(subscription =>
                nodeIds.Contains(subscription.NodeId) && !subscription.HealthCheckEmailEnabled)
            : db.NodeNotificationSubscriptions.Where(subscription =>
                nodeIds.Contains(subscription.NodeId) && !subscription.OutageEmailEnabled);
        var ownerRecipients = from owner in db.NodeOwners
                              where nodeIds.Contains(owner.NodeId) &&
                                    !preferences.Any(preference =>
                                        preference.NodeId == owner.NodeId && preference.UserId == owner.UserId)
                              select owner.UserId;
        return await ownerRecipients.Union(enabled.Select(subscription => subscription.UserId))
            .Distinct().ToListAsync(cancellationToken);
    }

    private async Task<(string Subject, string Body)> GetMessageDetailsAsync(
        DispatchControlRecord record, Outage outage, JsonElement payload, CancellationToken cancellationToken)
    {
        if (record.EventType is not ("health-check.requested" or "health-check.responded"))
        {
            var nodeIds = await db.OutageImpactSnapshots.AsNoTracking()
                .Where(snapshot => snapshot.OutageId == outage.Id && !snapshot.IsNotActuallyAffected)
                .Select(snapshot => snapshot.ImpactedNodeId).Distinct().ToListAsync(cancellationToken);
            var names = await db.Nodes.AsNoTracking().Where(node => nodeIds.Contains(node.Id))
                .OrderBy(node => node.Name).Select(node => node.Name).ToListAsync(cancellationToken);
            return ($"Accord incident: {outage.Title}",
                $"Incident update: {record.EventType}\n\n{outage.Title}\n{outage.Description ?? ""}\n" +
                $"Starts: {outage.StartsAt:O}\nEnds: {outage.EndsAt:O}\nResolved: {outage.ResolvedAt:O}\n" +
                $"Affected inventory: {string.Join(", ", names)}");
        }

        var nodeId = ReadGuid(payload, "nodeId");
        var node = await db.Nodes.AsNoTracking().Where(item => item.Id == nodeId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Health-check node {nodeId} is unavailable.");
        if (record.EventType == "health-check.requested")
            return ($"Accord health check: {node}",
                $"A health check has been requested for {node} as part of incident '{outage.Title}'.");

        var requestId = ReadGuid(payload, "requestId");
        var response = await (from request in db.OutageHealthCheckRequests.AsNoTracking()
                              join result in db.OutageHealthCheckResponses.AsNoTracking()
                                  on request.Id equals result.RequestId
                              where request.Id == requestId && request.NodeId == nodeId
                              select new { result.Result, result.Comments })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"Health-check response for request {requestId} is unavailable.");
        var comments = string.IsNullOrWhiteSpace(response.Comments) ? "" : $"\n{response.Comments}";
        var detail = $"Health check result for {node}: {response.Result}.{comments}";
        return ($"Accord health check: {node}", detail);
    }

    private static Guid ReadGuid(JsonElement payload, string propertyName)
    {
        foreach (var property in payload.EnumerateObject())
        {
            if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase) &&
                property.Value.TryGetGuid(out var value))
                return value;
        }
        return Guid.Empty;
    }
}
