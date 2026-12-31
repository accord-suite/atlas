namespace Accord.Shared.Inventory;

public static class PublicStatusPresentation
{
    public static (int Order, string ClassName, string Label) Describe(string? status) => status switch
    {
        "Outage" => (0, "outage", "Outage"),
        "Degraded" => (1, "degraded", "Degraded"),
        "Healthy" => (3, "operational", "Operational"),
        _ => (2, "unknown", "Unknown")
    };

    public static IEnumerable<PublicStatusServiceResponse> Ordered(PublicStatusPreviewResponse snapshot) =>
        snapshot.Services.OrderBy(item => Describe(item.Status).Order);

    public static (string ClassName, string Heading, string Count) Summary(PublicStatusPreviewResponse snapshot)
    {
        var worst = snapshot.Services.Select(item => Describe(item.Status)).MinBy(item => item.Order);
        var affected = snapshot.Services.Count(item => item.Status != "Healthy");
        return (worst.ClassName, worst.ClassName switch
        {
            "operational" => "All services operational",
            "outage" => "Service outage",
            "degraded" => "Degraded service",
            _ => "Status unavailable"
        }, affected == 0 ? $"Services: {snapshot.Services.Count}" : $"Affected: {affected} of {snapshot.Services.Count}");
    }
}
