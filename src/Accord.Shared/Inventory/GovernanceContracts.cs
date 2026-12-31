namespace Accord.Shared.Inventory;

public sealed record StartCampaignRequest(string? Title, Guid? OrgUnitId, DateOnly DueDate);
public sealed record AttestNodeRequest(string? Decision, string? Comments, uint? RowVersion);
public sealed record CampaignSummary(Guid Id, string Title, string Scope, DateOnly DueDate, int Total, int Answered,
    int Withdrawn, int Recommendations)
{
    public int Outstanding => Total - Answered - Withdrawn;
}
public sealed record CampaignItem(Guid NodeId, string Name, uint RowVersion, DateTimeOffset? LastVerifiedAt,
    bool CanRespond, bool Withdrawn, string? Decision, string? Comments, string? Reviewer, DateTimeOffset? ReviewedAt);
public sealed record CampaignDetails(CampaignSummary Campaign, IReadOnlyList<CampaignItem> Items);
public sealed record PartnerChange(Guid NodeId, string Name, string Actor, string Action, DateTimeOffset At);
public sealed record PartnerDashboard(IReadOnlyList<InventoryOrgUnitOption> OrgUnits,
    IReadOnlyList<NodeReferenceResponse> Pending, IReadOnlyList<PartnerChange> Changes);
