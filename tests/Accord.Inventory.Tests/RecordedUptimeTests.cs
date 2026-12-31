using Accord.Shared.Inventory;
using Xunit;

namespace Accord.Inventory.Tests;

public sealed class RecordedUptimeTests
{
    private static readonly Guid Node = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NoVisibleUnplannedIncidentsMeansFullRecordedUptime()
    {
        var outages = new[]
        {
            Incident(Now.AddDays(-2), Now.AddDays(-1), "Planned"),
            Incident(Now.AddDays(-2), Now.AddDays(-1), node: Guid.NewGuid()),
            Incident(Now.AddDays(-2), Now.AddDays(-1), activated: false)
        };
        Assert.Equal(100m, RecordedUptime.Percentage(Node, outages, Now, 90));
        Assert.Equal(100m, RecordedUptime.Percentage(Node, outages, Now, 365));
    }

    [Fact]
    public void OverlappingIncidentsAreCountedOnlyOnceInEachWindow()
    {
        var outages = new[]
        {
            Incident(Now.AddDays(-2), Now.AddDays(-1)),
            Incident(Now.AddDays(-1.5), Now.AddDays(-1)),
            Incident(Now.AddDays(-300), Now.AddDays(-299))
        };
        Assert.Equal(98.89m, RecordedUptime.Percentage(Node, outages, Now, 90));
        Assert.Equal(99.45m, RecordedUptime.Percentage(Node, outages, Now, 365));
    }

    [Fact]
    public void ManualStatusPeriodsAreIncludedWithoutDoubleCountingIncidents()
    {
        var outages = new[] { Incident(Now.AddDays(-2), Now.AddDays(-1)) };
        var manual = new[]
        {
            new RecordedStatusInterval(Now.AddDays(-1.5), Now.AddDays(-0.5)),
            new RecordedStatusInterval(Now.AddDays(-300), Now.AddDays(-299))
        };
        Assert.Equal(98.33m, RecordedUptime.Percentage(Node, outages, Now, 90, manual));
        Assert.Equal(99.32m, RecordedUptime.Percentage(Node, outages, Now, 365, manual));
    }

    [Fact]
    public void OngoingAndOutOfWindowIncidentsAreClipped()
    {
        var outages = new[]
        {
            Incident(Now.AddDays(-400), Now.AddDays(-364)),
            Incident(Now.AddHours(-12), null),
            Incident(Now.AddDays(1), null)
        };
        Assert.Equal(99.44m, RecordedUptime.Percentage(Node, outages, Now, 90));
        Assert.Equal(99.59m, RecordedUptime.Percentage(Node, outages, Now, 365));
    }

    private static OutageResponse Incident(DateTimeOffset start, DateTimeOffset? end, string type = "Unplanned",
        Guid? node = null, bool activated = true) =>
        new(Guid.NewGuid(), "Incident", null, type, "Major", "Rare",
            end is null ? "Active" : "Resolved", start, null, start, end, 1,
            [new(node ?? Node, "Component", "UserApplication", "Degraded", false)], [],
            activated ? start : null);
}
