namespace Accord.Shared.Inventory;

public static class RecordedUptime
{
    public static decimal Percentage(Guid nodeId, IEnumerable<OutageResponse> outages, DateTimeOffset now, int days,
        IEnumerable<RecordedStatusInterval>? manualIntervals = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(days);
        var start = now.AddDays(-days);
        var incidentIntervals = outages
            .Where(outage => outage.Type == "Unplanned" && outage.ActivatedAt is not null &&
                outage.AffectedNodes.Any(node => node.Id == nodeId))
            .Select(outage => new RecordedStatusInterval(outage.StartsAt, outage.ResolvedAt));
        var intervals = incidentIntervals.Concat(manualIntervals ?? [])
            .Select(interval => (Start: interval.StartsAt > start ? interval.StartsAt : start,
                End: interval.EndsAt is DateTimeOffset end && end < now ? end : now))
            .Where(interval => interval.End > interval.Start)
            .OrderBy(interval => interval.Start);
        var unavailable = TimeSpan.Zero;
        DateTimeOffset? currentStart = null, currentEnd = null;
        foreach (var interval in intervals)
        {
            if (currentEnd is null || interval.Start > currentEnd)
            {
                if (currentStart is not null) unavailable += currentEnd!.Value - currentStart.Value;
                currentStart = interval.Start;
                currentEnd = interval.End;
            }
            else if (interval.End > currentEnd) currentEnd = interval.End;
        }
        if (currentStart is not null) unavailable += currentEnd!.Value - currentStart.Value;
        return decimal.Round((1m - (decimal)unavailable.Ticks / TimeSpan.FromDays(days).Ticks) * 100m,
            2, MidpointRounding.AwayFromZero);
    }
}
