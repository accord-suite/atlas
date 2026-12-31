using System.Security.Claims;
using Accord.Api.Core.Services;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Accord.Inventory.Tests;

public sealed class IncidentWorkflowTests
{
    private static InventoryDbContext CreateContext()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__InventoryTest")
            ?? throw new InvalidOperationException("Set ConnectionStrings__InventoryTest to a dedicated, initialized test database.");
        return new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connectionString).Options);
    }

    private static ClaimsPrincipal Principal(string subject, string role = "FederatedPartner") =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, subject), new Claim(ClaimTypes.Role, role)], "test"));

    private static InventoryIncidentService Incidents(InventoryDbContext db)
    {
        var authorization = new NodeAuthorizationService(db);
        return new(db, authorization, Graph(db), new InventoryMutationLock(db),
            new InventoryAuditService(db, authorization));
    }

    private static InventoryGraphService Graph(InventoryDbContext db)
    {
        var authorization = new NodeAuthorizationService(db);
        return new(db, authorization, new InventoryMutationLock(db), new InventoryAuditService(db, authorization));
    }

    [Fact]
    public async Task OutageLifecyclePersistsImpactHistoryAndRejectsUnauthorizedVisibility()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Incident lifecycle {Guid.NewGuid():N}" };
        var admin = new User { DisplayName = "Incident administrator", ExternalSubjectId = subject };
        var root = NewNode(org.Id, "Outage root");
        var downstream = NewNode(org.Id, "Outage downstream");
        db.AddRange(org, admin, root, downstream);
        await db.SaveChangesAsync();
        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var edge = await graph.CreateAsync(principal, downstream.Id, new(root.Id), default);
        Assert.Equal(InventoryResultCode.Success, edge.Code);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetApprovalAsync(principal, downstream.Id, edge.Id!.Value,
                (short)DependencyApprovalStatus.Approved, default)).Code);

        var incidents = Incidents(db);
        var create = await incidents.CreateAsync(principal, CreateRequest([root.Id]), default);
        Assert.Equal(InventoryResultCode.Success, create.Code);
        var outageId = create.Id!.Value;
        db.ChangeTracker.Clear();

        await using (var reopenedDb = CreateContext())
        {
            Assert.True(await reopenedDb.Outages.AnyAsync(item => item.Id == outageId));
            Assert.Equal(2, await reopenedDb.OutageImpactSnapshots.CountAsync(snapshot => snapshot.OutageId == outageId));
            Assert.Equal(HealthStatus.Degraded, await EffectiveStatusAsync(reopenedDb, root.Id));
        }

        var outage = await incidents.GetAsync(principal, outageId, default);
        Assert.NotNull(outage);
        Assert.Equal("Active", outage.Status);
        Assert.Equal(2, outage.AffectedNodes.Count);
        Assert.Equal("Degraded", outage.AffectedNodes.Single(node => node.Id == root.Id).ImpactStatus);
        Assert.Equal(2, await db.OutageImpactSnapshots.CountAsync(snapshot => snapshot.OutageId == outageId));
        Assert.Contains(await Graph(db).GetStatusHistoryAsync(principal, root.Id, default) ?? [],
            entry => entry.Status == "Degraded" && entry.IsEffective);
        Assert.Single(await db.DispatchControlRecords.Where(record => record.AggregateId == outageId).ToListAsync());
        Assert.Single(await db.InventoryAuditRecords.Where(record => record.TargetId == outageId).ToListAsync());

        var edit = await incidents.UpdateAsync(principal, outageId,
            new(outage.RowVersion, outage.Title, outage.Description, (short)IncidentSeverity.Moderate,
                (short)IncidentFrequency.Intermittent, null), default);
        Assert.Equal(InventoryResultCode.Success, edit.Code);
        db.ChangeTracker.Clear();
        outage = await incidents.GetAsync(principal, outageId, default);
        Assert.NotNull(outage);
        Assert.Equal("Outage", outage.AffectedNodes[0].ImpactStatus);

        Assert.Equal(InventoryResultCode.Success,
            (await incidents.AddUpdateAsync(principal, outageId, "Investigating the provider.", default)).Code);
        db.ChangeTracker.Clear();
        outage = await incidents.GetAsync(principal, outageId, default);
        Assert.NotNull(outage);
        Assert.Equal("Investigating the provider.", Assert.Single(outage.Updates).Message);

        Assert.Equal(InventoryResultCode.Success,
            (await incidents.ResolveAsync(principal, outageId, outage.RowVersion, default)).Code);
        db.ChangeTracker.Clear();
        Assert.Equal(HealthStatus.Healthy, await EffectiveStatusAsync(db, root.Id));
        Assert.Equal(HealthStatus.Healthy, await EffectiveStatusAsync(db, downstream.Id));
        Assert.Equal(2, await db.NodeStatuses.CountAsync(status =>
            status.NodeId == root.Id && !status.IsEffective && status.SourceId == outageId));
        Assert.Equal(4, await db.DispatchControlRecords.CountAsync(record => record.AggregateId == outageId));

        var outsiderSubject = Guid.NewGuid().ToString();
        db.Users.Add(new User { DisplayName = "Unprivileged reader", ExternalSubjectId = outsiderSubject });
        await db.SaveChangesAsync();
        Assert.Null(await incidents.GetAsync(Principal(outsiderSubject), outageId, default));
        Assert.Equal(InventoryResultCode.Forbidden,
            (await incidents.CreateAsync(Principal(outsiderSubject), CreateRequest([root.Id]), default)).Code);
    }

    [Fact]
    public async Task NotActuallyAffectedCorrectionIsScopedToItsOutageSource()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Incident correction {Guid.NewGuid():N}" };
        var admin = new User { DisplayName = "Incident administrator", ExternalSubjectId = subject };
        var root = NewNode(org.Id, "Correction root");
        var downstream = NewNode(org.Id, "Correction target");
        db.AddRange(org, admin, root, downstream);
        await db.SaveChangesAsync();
        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var edge = await graph.CreateAsync(principal, downstream.Id, new(root.Id), default);
        Assert.Equal(InventoryResultCode.Success,
            (await graph.SetApprovalAsync(principal, downstream.Id, edge.Id!.Value,
                (short)DependencyApprovalStatus.Approved, default)).Code);
        var incidents = Incidents(db);
        var severeRequest = CreateRequest([root.Id]) with
        {
            Severity = (short)IncidentSeverity.Major,
            Frequency = (short)IncidentFrequency.Intermittent
        };
        var first = await incidents.CreateAsync(principal, severeRequest, default);
        var second = await incidents.CreateAsync(principal, severeRequest, default);
        Assert.Equal(InventoryResultCode.Success, first.Code);
        Assert.Equal(InventoryResultCode.Success, second.Code);
        Assert.Equal(HealthStatus.Outage, await EffectiveStatusAsync(db, downstream.Id));

        Assert.Equal(InventoryResultCode.Success,
            (await incidents.MarkNotActuallyAffectedAsync(principal, first.Id!.Value, downstream.Id, default)).Code);
        db.ChangeTracker.Clear();
        Assert.Equal(HealthStatus.Outage, await EffectiveStatusAsync(db, downstream.Id));

        var secondOutage = await incidents.GetAsync(principal, second.Id!.Value, default);
        Assert.NotNull(secondOutage);
        Assert.Equal(InventoryResultCode.Success,
            (await incidents.ResolveAsync(principal, second.Id.Value, secondOutage.RowVersion, default)).Code);
        db.ChangeTracker.Clear();
        Assert.Equal(HealthStatus.Outage, await EffectiveStatusAsync(db, root.Id));
        Assert.Equal(HealthStatus.Healthy, await EffectiveStatusAsync(db, downstream.Id));
        Assert.All(await db.OutageImpactSnapshots.Where(snapshot =>
                snapshot.OutageId == first.Id && snapshot.ImpactedNodeId == downstream.Id).ToListAsync(),
            snapshot => Assert.True(snapshot.IsNotActuallyAffected));
    }

    [Fact]
    public async Task PlannedMaintenancePreviewAndHealthChecksEnforceOwnerAuthorization()
    {
        await using var db = CreateContext();
        var adminSubject = Guid.NewGuid().ToString();
        var ownerSubject = Guid.NewGuid().ToString();
        var outsiderSubject = Guid.NewGuid().ToString();
        var deskSubject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Health check {Guid.NewGuid():N}" };
        var admin = new User { DisplayName = "Incident administrator", ExternalSubjectId = adminSubject };
        var owner = new User { DisplayName = "Service owner", ExternalSubjectId = ownerSubject };
        var outsider = new User { DisplayName = "Other user", ExternalSubjectId = outsiderSubject };
        var desk = new User { DisplayName = "Service desk", ExternalSubjectId = deskSubject };
        var node = NewNode(org.Id, "Maintenance target");
        db.AddRange(org, admin, owner, outsider, desk, node, new NodeOwner
        {
            NodeId = node.Id, UserId = owner.Id, OwnerType = NodeOwnerType.Technical
        });
        await db.SaveChangesAsync();
        var adminPrincipal = Principal(adminSubject, "IncidentAdmin");
        var incidents = Incidents(db);
        var startsAt = DateTimeOffset.UtcNow.AddHours(3);
        var planned = CreateRequest([node.Id]) with
        {
            Type = (short)OutageType.Planned,
            StartsAt = startsAt,
            EndsAt = startsAt.AddHours(1)
        };
        var result = await incidents.CreateAsync(adminPrincipal, planned, default);
        Assert.Equal(InventoryResultCode.Success, result.Code);
        var outage = await incidents.GetAsync(adminPrincipal, result.Id!.Value, default);
        Assert.NotNull(outage);
        Assert.Equal("Scheduled", outage.Status);
        Assert.Equal(InventoryResultCode.Conflict,
            (await incidents.ActivateAsync(adminPrincipal, result.Id.Value, default)).Code);
        Assert.Equal(HealthStatus.Healthy, await EffectiveStatusAsync(db, node.Id));
        Assert.Equal(InventoryResultCode.Success,
            (await incidents.CreateHealthChecksAsync(adminPrincipal, result.Id.Value,
                new([node.Id]), default)).Code);

        var ownerPrincipal = Principal(ownerSubject);
        var tasks = await incidents.MyHealthChecksAsync(ownerPrincipal, default);
        Assert.NotNull(tasks);
        Assert.Equal(result.Id, Assert.Single(tasks).OutageId);
        Assert.Empty(await incidents.MyHealthChecksAsync(Principal(outsiderSubject), default) ?? []);
        Assert.Equal(InventoryResultCode.Success,
            (await incidents.SubmitHealthCheckAsync(ownerPrincipal, tasks[0].Id,
                new(null, (short)HealthCheckResult.Fail, "Service remains unavailable."), default)).Code);
        Assert.Single(await db.OutageHealthCheckResponses.Where(response =>
            response.RespondedByUserId == owner.Id).ToListAsync());
        var recordedResponses = await incidents.GetHealthChecksAsync(adminPrincipal, result.Id.Value, default);
        var recordedResponse = Assert.Single(recordedResponses!);
        Assert.Equal((short)HealthCheckResult.Fail, recordedResponse.Result);
        Assert.Equal("Service owner", recordedResponse.RespondedBy);
        var deskPrincipal = Principal(deskSubject, "ServiceDesk");
        var deskResponse = Assert.Single((await incidents.GetHealthChecksAsync(deskPrincipal, result.Id.Value, default))!);
        Assert.Equal((short)HealthCheckResult.Fail, deskResponse.Result);
        Assert.Equal("Service remains unavailable.", deskResponse.Comments);
        Assert.Null(await incidents.GetHealthChecksAsync(ownerPrincipal, result.Id.Value, default));
        Assert.Null(await incidents.GetHealthChecksAsync(Principal(Guid.NewGuid().ToString(), "ServiceDesk"), result.Id.Value, default));
        Assert.Equal(InventoryResultCode.Forbidden,
            (await incidents.CreateHealthChecksAsync(deskPrincipal, result.Id.Value, new([node.Id]), default)).Code);

        var conflicts = await incidents.PreviewMaintenanceAsync(Principal(outsiderSubject),
            new([node.Id], startsAt.AddMinutes(30), startsAt.AddHours(2)), default);
        Assert.Null(conflicts);
        conflicts = await incidents.PreviewMaintenanceAsync(adminPrincipal,
            new([node.Id], startsAt.AddMinutes(30), startsAt.AddHours(2)), default);
        Assert.Equal("Maintenance target", Assert.Single(conflicts!).NodeName);
        Assert.Equal(InventoryResultCode.Conflict,
            (await incidents.CreateHealthChecksAsync(adminPrincipal, result.Id.Value,
                new([node.Id]), default)).Code);
    }

    [Fact]
    public async Task HistoricalOutageRecordsImpactWithoutChangingCurrentStatus()
    {
        await using var db = CreateContext();
        var subject = Guid.NewGuid().ToString();
        var org = new OrgUnit { Name = $"Historical outage {Guid.NewGuid():N}" };
        var admin = new User { DisplayName = "Incident administrator", ExternalSubjectId = subject };
        var root = NewNode(org.Id, "Historical root");
        var downstream = NewNode(org.Id, "Historical downstream");
        db.AddRange(org, admin, root, downstream);
        await db.SaveChangesAsync();
        var principal = Principal(subject, "SystemAdmin");
        var graph = Graph(db);
        var edge = await graph.CreateAsync(principal, downstream.Id, new(root.Id), default);
        Assert.Equal(InventoryResultCode.Success, (await graph.SetApprovalAsync(
            principal, downstream.Id, edge.Id!.Value, (short)DependencyApprovalStatus.Approved, default)).Code);
        var start = DateTimeOffset.UtcNow.AddHours(-12);
        var end = start.AddHours(6);
        var incidents = Incidents(db);
        var result = await incidents.CreateAsync(principal,
            CreateRequest([root.Id]) with { StartsAt = start, EndsAt = end }, default);
        Assert.Equal(InventoryResultCode.Success, result.Code);
        db.ChangeTracker.Clear();
        var outage = (await incidents.GetAsync(principal, result.Id!.Value, default))!;
        Assert.Equal("Resolved", outage.Status);
        Assert.Equal(end.ToUnixTimeMilliseconds(), outage.ResolvedAt!.Value.ToUnixTimeMilliseconds());
        Assert.Contains(outage.AffectedNodes, item => item.Id == downstream.Id);
        Assert.Equal(HealthStatus.Healthy, await EffectiveStatusAsync(db, root.Id));
        Assert.False(await db.NodeStatuses.AnyAsync(item => item.SourceId == result.Id));
        Assert.Equal(99.72m, RecordedUptime.Percentage(downstream.Id, [outage], end, 90));
        var invalid = await incidents.CreateAsync(principal,
            CreateRequest([root.Id]) with { StartsAt = start, EndsAt = start }, default);
        Assert.Equal(InventoryResultCode.Invalid, invalid.Code);
    }

    private static CreateOutageRequest CreateRequest(IReadOnlyList<Guid> nodes) =>
        new("Synthetic outage", "For an isolated workflow test.", (short)OutageType.Unplanned,
            (short)IncidentSeverity.Moderate, (short)IncidentFrequency.Rare,
            DateTimeOffset.UtcNow.AddMinutes(-1), null, nodes);

    private static async Task<HealthStatus> EffectiveStatusAsync(InventoryDbContext db, Guid nodeId) =>
        await db.NodeStatuses.Where(status => status.NodeId == nodeId &&
                status.IsEffective && status.EffectiveTo == null)
            .Select(status => (HealthStatus?)status.Status).SingleOrDefaultAsync() ?? HealthStatus.Healthy;

    private static Node NewNode(Guid orgId, string name) => new()
    {
        OrgUnitId = orgId,
        Name = name,
        ArchitectureLayer = ArchitectureLayer.ApplicationProcess,
        NodeKind = NodeKind.UserApplication,
        Environment = EnvironmentType.Prod,
        LifecycleStage = LifecycleStage.Active,
        CriticalityTier = CriticalityTier.Tier1MissionCritical,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };
}
