namespace Accord.Domain.Inventory;

public sealed class AttestationCampaign
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Title { get; set; } = "";
    public Guid? OrgUnitId { get; set; }
    public DateOnly DueDate { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AttestationReview
{
    public Guid CampaignId { get; set; }
    public Guid NodeId { get; set; }
    public string? Decision { get; set; }
    public string? Comments { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}
