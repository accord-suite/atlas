using System.Data;
using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public sealed class GovernanceService(InventoryDbContext db, NodeAuthorizationService authorization,
    InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    public async Task<PartnerDashboard?> DashboardAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var user = await authorization.ResolveUserIdAsync(principal, ct);
        if (user is null || !NodeAuthorizationService.IsInventoryManager(principal)) return null;
        var orgs = await db.OrgUnits.OrderBy(o => o.Name).Select(o => new InventoryOrgUnitOption(o.Id, o.Name)).ToListAsync(ct);
        var pending = await db.Nodes.Where(n => n.NeedsApproval).OrderBy(n => n.UpdatedAt)
            .Select(n => new NodeReferenceResponse(n.Id, n.Name, n.NodeKind.ToString(), null)).ToListAsync(ct);
        var changes = await (from entry in db.InventoryAuditRecords
                             join actor in db.Users on entry.ActorUserId equals actor.Id
                             join node in db.Nodes on entry.TargetId equals node.Id
                             where entry.ActorRole == "FederatedPartner" &&
                                 (entry.Action.StartsWith("node.") || entry.Action.StartsWith("dependency."))
                             orderby entry.CreatedAt descending, entry.Id descending
                             select new PartnerChange(node.Id, node.Name, actor.DisplayName, entry.Action, entry.CreatedAt))
            .Take(100).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new(orgs, pending, changes);
    }

    public async Task<InventoryResult> LaunchAsync(ClaimsPrincipal principal, StartCampaignRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 160 ||
            request.DueDate < DateOnly.FromDateTime(DateTime.UtcNow))
            return new(InventoryResultCode.Invalid, "Enter a campaign name and a due date of today (UTC) or later.");
        await using var transaction = await mutationLock.BeginAsync(ct);
        var user = await authorization.ResolveUserIdAsync(principal, ct);
        if (user is null || !NodeAuthorizationService.IsInventoryManager(principal))
            return new(InventoryResultCode.Forbidden);
        var ids = await (from node in db.Nodes join org in db.OrgUnits on node.OrgUnitId equals org.Id
                         where node.LifecycleStage != LifecycleStage.Retired &&
                            (request.OrgUnitId == null || node.OrgUnitId == request.OrgUnitId)
                         select node.Id).ToListAsync(ct);
        if (ids.Count == 0) return new(InventoryResultCode.Invalid, "This scope contains no eligible nodes.");
        var campaign = new AttestationCampaign
        {
            Title = request.Title.Trim(), OrgUnitId = request.OrgUnitId, DueDate = request.DueDate,
            CreatedByUserId = user.Value, CreatedAt = DateTimeOffset.UtcNow
        };
        db.AttestationCampaigns.Add(campaign);
        db.AttestationReviews.AddRange(ids.Select(id => new AttestationReview { CampaignId = campaign.Id, NodeId = id }));
        await audit.RecordAsync(principal, campaign.Id, "campaign.launch", ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(InventoryResultCode.Success, Id: campaign.Id);
    }

    private IQueryable<Guid> Assignments(ClaimsPrincipal principal, Guid user)
    {
        var grants = from grant in db.NodeGroupPermissions
                     join groupRecord in db.Groups on grant.GroupId equals groupRecord.Id
                     join org in db.OrgUnits on groupRecord.OrgUnitId equals org.Id
                     join member in db.GroupMembers on groupRecord.Id equals member.GroupId
                     where member.UserId == user && grant.AccessLevel >= NodeAccessLevel.Write
                     select grant.NodeId;
        return authorization.VisibleNodes(principal, user)
            .Where(n => n.CanRead && (grants.Contains(n.Id) || db.NodeOwners.Any(o => o.UserId == user && o.NodeId == n.Id)))
            .Select(n => n.Id);
    }

    private IQueryable<CampaignSummary> Summaries(ClaimsPrincipal principal, Guid user, Guid? id = null)
    {
        var assigned = Assignments(principal, user);
        var manager = NodeAuthorizationService.IsInventoryManager(principal);
        var reviews = db.AttestationReviews.Where(r => manager || assigned.Contains(r.NodeId));
        return from campaign in db.AttestationCampaigns
               where (id == null || campaign.Id == id) && reviews.Any(r => r.CampaignId == campaign.Id)
               orderby campaign.CreatedAt descending
               select new CampaignSummary(campaign.Id, campaign.Title,
                   campaign.OrgUnitId == null ? "All org units" :
                       db.OrgUnits.Where(o => o.Id == campaign.OrgUnitId).Select(o => o.Name).FirstOrDefault() ?? "Archived unit",
                   campaign.DueDate, reviews.Count(r => r.CampaignId == campaign.Id),
                   reviews.Count(r => r.CampaignId == campaign.Id && r.Decision != null),
                   reviews.Count(r => r.CampaignId == campaign.Id && r.Decision == null &&
                       db.Nodes.Any(n => n.Id == r.NodeId && n.LifecycleStage == LifecycleStage.Retired)),
                   reviews.Count(r => r.CampaignId == campaign.Id &&
                       (r.Decision == "NeedsUpdate" || r.Decision == "RecommendRetire")));
    }

    public async Task<List<CampaignSummary>?> ListAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var user = await authorization.ResolveUserIdAsync(principal, ct);
        return user is null ? null : await Summaries(principal, user.Value).ToListAsync(ct);
    }

    public async Task<CampaignDetails?> DetailsAsync(ClaimsPrincipal principal, Guid id, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var user = await authorization.ResolveUserIdAsync(principal, ct);
        if (user is null) return null;
        var campaign = await Summaries(principal, user.Value, id).SingleOrDefaultAsync(ct);
        if (campaign is null) return null;
        var assigned = Assignments(principal, user.Value);
        var manager = NodeAuthorizationService.IsInventoryManager(principal);
        var items = await (from review in db.AttestationReviews
                           join node in db.Nodes on review.NodeId equals node.Id
                           where review.CampaignId == id && (manager || assigned.Contains(node.Id))
                           orderby review.Decision != null, node.Name
                           select new CampaignItem(node.Id, node.Name, node.RowVersion, node.LastVerifiedAt,
                               review.Decision == null && node.LifecycleStage != LifecycleStage.Retired && assigned.Contains(node.Id),
                               review.Decision == null && node.LifecycleStage == LifecycleStage.Retired,
                               review.Decision, manager || review.ReviewedByUserId == user ? review.Comments : null,
                               manager ? db.Users.Where(u => u.Id == review.ReviewedByUserId)
                                   .Select(u => u.DisplayName).FirstOrDefault() : null, review.ReviewedAt)).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new(campaign, items);
    }

    public async Task<InventoryResult> RespondAsync(ClaimsPrincipal principal, Guid campaignId, Guid nodeId,
        AttestNodeRequest request, CancellationToken ct)
    {
        if (request.Decision is not ("ConfirmedAccurate" or "NeedsUpdate" or "RecommendRetire") ||
            request.Comments?.Length > 1000 || request.RowVersion is null)
            return new(InventoryResultCode.Invalid, "Select a decision and provide the reviewed version.");
        await using var transaction = await mutationLock.BeginAsync(ct);
        var user = await authorization.ResolveUserIdAsync(principal, ct);
        if (user is null || !await Assignments(principal, user.Value).ContainsAsync(nodeId, ct))
            return new(InventoryResultCode.NotFound);
        var review = await db.AttestationReviews.SingleOrDefaultAsync(r => r.CampaignId == campaignId && r.NodeId == nodeId, ct);
        if (review is null) return new(InventoryResultCode.NotFound);
        var node = await db.Nodes.SingleAsync(n => n.Id == nodeId, ct);
        if (node.LifecycleStage == LifecycleStage.Retired || node.RowVersion != request.RowVersion || review.Decision != null)
            return new(InventoryResultCode.Conflict, "The node or review changed. Refresh before responding.");
        review.Decision = request.Decision;
        review.Comments = request.Comments?.Trim();
        review.ReviewedByUserId = user;
        review.ReviewedAt = DateTimeOffset.UtcNow;
        if (request.Decision == "ConfirmedAccurate") node.LastVerifiedAt = review.ReviewedAt;
        await audit.RecordAsync(principal, nodeId, "attestation.respond", ct, campaignId);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(InventoryResultCode.Success);
    }
}
