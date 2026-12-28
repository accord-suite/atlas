namespace Accord.Domain.Inventory;

public enum TechnologySublayer : short { HostedService = 1, ComputeHost = 2 }

public class Vendor : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? Notes { get; set; }
    public uint RowVersion { get; set; }
}

public class ApplicationProfile
{
    public Guid NodeId { get; set; }
    public Guid? VendorId { get; set; }
    public bool HasSupportContract { get; set; }
    public string? DeploymentMethod { get; set; }
    public string? TargetState { get; set; }
    public decimal? AssessmentScore { get; set; }
    public string? TechnicalFit { get; set; }
    public string? StandardsStatus { get; set; }
    public bool IsCentrallyManaged { get; set; }
    public bool? WafEnabled { get; set; }
    public bool? InternetFacing { get; set; }
    public string? DataResidency { get; set; }
    public string? Rto { get; set; }
    public string? Rpo { get; set; }
    public string? TicketCategoryQueue { get; set; }
    public string? SupportTier { get; set; }
    public string? Aliases { get; set; }
}

public class IntegrationProfile
{
    public Guid NodeId { get; set; }
    public string? InterfaceType { get; set; }
    public string? Direction { get; set; }
    public string? Frequency { get; set; }
    public string? Volume { get; set; }
    public string? DataFormat { get; set; }
    public decimal? AssessmentScore { get; set; }
    public string? SlaWindow { get; set; }
}

public class ComponentProfile
{
    public Guid NodeId { get; set; }
    public TechnologySublayer? TechnologySublayer { get; set; }
    public string? HostnameOrFqdn { get; set; }
    public string? IpOrSubnet { get; set; }
    public string? OsPlatform { get; set; }
    public string? HostingLocation { get; set; }
    public string? PatchWindow { get; set; }
    public string? MonitoringUrl { get; set; }
}
