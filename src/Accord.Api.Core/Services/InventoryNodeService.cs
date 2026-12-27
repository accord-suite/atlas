using System.Data;
using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public enum InventoryResultCode { Success, Invalid, Forbidden, NotFound }
public sealed record InventoryResult(InventoryResultCode Code, string? Error = null, Guid? Id = null);
public sealed record NodeReadResult(NodeReferenceResponse? Reference, NodeDetailsResponse? Details);

public class InventoryNodeService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock)
{
    public virtual async Task<IReadOnlyList<NodeReferenceResponse>?> ListAsync(
        ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var userId = await authorization.ResolveUserIdAsync(principal, cancellationToken);
        if (userId is null) return null;
        var privileged = principal.IsInRole("SystemAdmin") || principal.IsInRole("IncidentAdmin") ||
                         principal.IsInRole("ServiceDesk") || principal.IsInRole("GovernanceAdmin");
        var nodes = await (from node in db.Nodes.AsNoTracking()
                           join org in db.OrgUnits.AsNoTracking() on node.OrgUnitId equals org.Id
                           where privileged || node.VisibilityTier == VisibilityTier.Internal ||
                                 node.VisibilityTier == VisibilityTier.Public ||
                                 (from permission in db.NodeGroupPermissions.AsNoTracking()
                                  join grp in db.Groups.AsNoTracking() on permission.GroupId equals grp.Id
                                  join groupOrg in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals groupOrg.Id
                                  join member in db.GroupMembers.AsNoTracking() on grp.Id equals member.GroupId
                                  where permission.NodeId == node.Id && member.UserId == userId.Value
                                  select permission.NodeId).Any()
                           orderby node.Name, node.Id
                           select new { node.Id, node.Name, node.NodeKind }).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return nodes.Select(node => new NodeReferenceResponse(node.Id, node.Name, node.NodeKind.ToString(), null)).ToArray();
    }

    public virtual async Task<NodeReadResult?> GetAsync(ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return null;
        NodeReadResult result;
        if (access == NodeAccessLevel.Reference)
        {
            var node = await db.Nodes.AsNoTracking().Where(item => item.Id == id)
                .Select(item => new { item.Id, item.Name, item.NodeKind }).SingleAsync(cancellationToken);
            result = new(new NodeReferenceResponse(node.Id, node.Name, node.NodeKind.ToString(), null), null);
        }
        else
        {
            var node = await db.Nodes.AsNoTracking().Where(item => item.Id == id)
                .Select(item => new { item.Id, item.Name, item.NodeKind, item.OrgUnitId, item.Environment,
                    item.LifecycleStage, item.CriticalityTier, item.VisibilityTier, item.PublicDisplayName,
                    item.Description, item.ServiceUrl, item.DocumentationUrl, item.KnowledgebaseUrl, item.CodeRepoUrl })
                .SingleAsync(cancellationToken);
            result = new(null, new NodeDetailsResponse(node.Id, node.Name, node.NodeKind.ToString(), null, node.OrgUnitId,
                node.Environment.ToString(), node.LifecycleStage.ToString(), node.CriticalityTier.ToString(),
                node.VisibilityTier.ToString(), node.PublicDisplayName, node.Description, node.ServiceUrl,
                node.DocumentationUrl, node.KnowledgebaseUrl, node.CodeRepoUrl));
        }
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public virtual async Task<InventoryResult> CreateAsync(
        ClaimsPrincipal principal, CreateNodeRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return new(InventoryResultCode.Invalid, "Name is required and must be at most 200 characters.");
        if (!Enum.IsDefined(typeof(NodeKind), request.NodeKind) ||
            !Enum.IsDefined(typeof(EnvironmentType), request.Environment) ||
            !Enum.IsDefined(typeof(LifecycleStage), request.LifecycleStage) ||
            !Enum.IsDefined(typeof(CriticalityTier), request.CriticalityTier))
            return new(InventoryResultCode.Invalid, "Select valid node attributes.");
        var kind = (NodeKind)request.NodeKind;
        var layer = kind switch
        {
            NodeKind.TechComponent => ArchitectureLayer.Technology,
            NodeKind.UserApplication or NodeKind.AutomatedProcess or NodeKind.ManualProcess => ArchitectureLayer.ApplicationProcess,
            NodeKind.BusinessService or NodeKind.BusinessCapability => ArchitectureLayer.Business,
            _ => throw new InvalidOperationException("Unexpected node kind.")
        };
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.CanCreateAsync(principal, request.OrgUnitId, request.OwnerGroupId, layer, cancellationToken))
            return new(InventoryResultCode.Forbidden, "You cannot create a node for this organization and owner group.");
        var now = DateTimeOffset.UtcNow;
        var node = new Node
        {
            Name = name,
            NodeKind = kind,
            ArchitectureLayer = layer,
            OrgUnitId = request.OrgUnitId,
            Environment = (EnvironmentType)request.Environment,
            LifecycleStage = (LifecycleStage)request.LifecycleStage,
            CriticalityTier = (CriticalityTier)request.CriticalityTier,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Nodes.Add(node);
        if (request.OwnerGroupId is Guid ownerGroupId)
            db.NodeGroupPermissions.Add(new NodeGroupPermission { NodeId = node.Id, GroupId = ownerGroupId, AccessLevel = NodeAccessLevel.Owner });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: node.Id);
    }

    public virtual async Task<InventoryResult> RenameAsync(
        ClaimsPrincipal principal, Guid id, string? name, CancellationToken cancellationToken)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 200)
            return new(InventoryResultCode.Invalid, "Name is required and must be at most 200 characters.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden, "Write access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        node.Name = trimmed;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> SetVisibilityAsync(
        ClaimsPrincipal principal, Guid id, short? visibility, CancellationToken cancellationToken)
    {
        if (visibility is null || !Enum.IsDefined(typeof(VisibilityTier), visibility.Value))
            return new(InventoryResultCode.Invalid, "Select a valid visibility tier.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Owner) return new(InventoryResultCode.Forbidden, "Owner access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == id, cancellationToken);
        node.VisibilityTier = (VisibilityTier)visibility.Value;
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> SetGroupAccessAsync(
        ClaimsPrincipal principal, Guid nodeId, Guid groupId, short? accessLevel, CancellationToken cancellationToken)
    {
        if (accessLevel is not null && !Enum.IsDefined(typeof(NodeAccessLevel), accessLevel.Value))
            return new(InventoryResultCode.Invalid, "Select a valid access level.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, nodeId, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Owner) return new(InventoryResultCode.Forbidden, "Owner access is required.");
        var groupExists = await (from grp in db.Groups.AsNoTracking()
                                 join org in db.OrgUnits.AsNoTracking() on grp.OrgUnitId equals org.Id
                                 where grp.Id == groupId select grp.Id).AnyAsync(cancellationToken);
        if (!groupExists) return new(InventoryResultCode.NotFound);
        var grant = await db.NodeGroupPermissions.SingleOrDefaultAsync(
            item => item.NodeId == nodeId && item.GroupId == groupId, cancellationToken);
        if (accessLevel is null && grant is not null) db.NodeGroupPermissions.Remove(grant);
        else if (accessLevel is not null && grant is null)
            db.NodeGroupPermissions.Add(new NodeGroupPermission { NodeId = nodeId, GroupId = groupId, AccessLevel = (NodeAccessLevel)accessLevel.Value });
        else if (accessLevel is not null && grant is not null) grant.AccessLevel = (NodeAccessLevel)accessLevel.Value;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }
}
