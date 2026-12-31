using System.Diagnostics;
using System.Security.Claims;
using Accord.Api.Core.Services;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Accord.Worker.PublicStatus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Accord.Inventory.Tests;

[Collection("Dispatch worker")]
public sealed class PublicStatusWorkflowTests
{
    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("ConnectionStrings__InventoryTest")
        ?? throw new InvalidOperationException("Set ConnectionStrings__InventoryTest to a dedicated, initialized test database.");

    private static InventoryDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(ConnectionString).Options);

    [Fact]
    public void PublishedStatusPrioritizesDisruptionsAndNeverClaimsAnEmptyListIsHealthy()
    {
        var renderer = new PublicStatusHtmlRenderer();
        var html = renderer.Render(new(DateTimeOffset.UtcNow, [
            new("Service A", "Healthy"), new("Service B", "Outage"), new("Service C", "Degraded")
        ])).Html;
        Assert.Contains("Affected: 2 of 3", html);
        Assert.True(html.IndexOf("Service B", StringComparison.Ordinal) < html.IndexOf("Service A", StringComparison.Ordinal));
        var empty = renderer.Render(new(DateTimeOffset.UtcNow, [])).Html;
        Assert.DoesNotContain("All services operational", empty);
        Assert.Contains("No public production services", empty);
    }

    [Fact]
    public async Task ExportContainsOnlyEligiblePublicProductionFieldsAndEscapesNames()
    {
        await using var db = CreateContext();
        var unique = Guid.NewGuid().ToString("N");
        var org = new OrgUnit { Name = $"Public status org {unique}" };
        var publicNode = NewNode(org.Id, $"Internal name {unique}", VisibilityTier.Public, EnvironmentType.Prod,
            LifecycleStage.Active, $"Public <script>{unique}</script>");
        var internalNode = NewNode(org.Id, $"Restricted internal name {unique}", VisibilityTier.Internal,
            EnvironmentType.Prod, LifecycleStage.Active, $"Internal label {unique}");
        var nonProductionNode = NewNode(org.Id, $"Non-production internal name {unique}", VisibilityTier.Public,
            EnvironmentType.Test, LifecycleStage.Active, $"Non-production label {unique}");
        var retiredNode = NewNode(org.Id, $"Retired internal name {unique}", VisibilityTier.Public,
            EnvironmentType.Prod, LifecycleStage.Retired, $"Retired label {unique}");
        var unlabeledNode = NewNode(org.Id, $"Unlabeled internal name {unique}", VisibilityTier.Public,
            EnvironmentType.Prod, LifecycleStage.Active, null);
        db.AddRange(org, publicNode, internalNode, nonProductionNode, retiredNode, unlabeledNode);
        db.NodeStatuses.AddRange(
            EffectiveStatus(publicNode.Id, HealthStatus.Outage),
            EffectiveStatus(internalNode.Id, HealthStatus.Degraded));
        await db.SaveChangesAsync();

        var snapshot = await new PublicStatusSnapshotService(db).ExportAsync(default);
        var publicService = Assert.Single(snapshot.Services, service => service.Name == publicNode.PublicDisplayName);
        Assert.Equal(nameof(HealthStatus.Outage), publicService.Status);

        var artifact = new PublicStatusHtmlRenderer().Render(snapshot);
        Assert.Contains($"Public &lt;script&gt;{unique}&lt;/script&gt;", artifact.Html);
        Assert.DoesNotContain($"Internal name {unique}", artifact.Html);
        Assert.DoesNotContain($"Restricted internal name {unique}", artifact.Html);
        Assert.DoesNotContain($"Internal label {unique}", artifact.Html);
        Assert.DoesNotContain($"Non-production label {unique}", artifact.Html);
        Assert.DoesNotContain($"Retired label {unique}", artifact.Html);
        Assert.DoesNotContain($"Unlabeled internal name {unique}", artifact.Html);
        Assert.Contains("lang=\"en\"", artifact.Html);
        Assert.Contains("name=\"viewport\"", artifact.Html);
        Assert.Contains("component-status-banner outage", artifact.Html);
        Assert.Contains("component-status-list", artifact.Html);
        Assert.Contains("Service outage", artifact.Html);
        Assert.Contains("Outage", artifact.Html);
        Assert.DoesNotContain("<script>", artifact.Html);
        Assert.DoesNotContain("https://", artifact.Html);
        Assert.True(artifact.Html.Length < 50_000);
    }

    [Fact]
    public async Task StatusAndVisibilityChangesCoalesceAndRetryPreservesLastArtifact()
    {
        await using var db = CreateContext();
        var unique = Guid.NewGuid().ToString("N");
        var org = new OrgUnit { Name = $"Public status workflow org {unique}" };
        var subject = Guid.NewGuid().ToString();
        var actor = new User { DisplayName = $"Public status actor {unique}", ExternalSubjectId = subject };
        var node = NewNode(org.Id, $"Public status internal {unique}", VisibilityTier.Public,
            EnvironmentType.Prod, LifecycleStage.Active, $"Public status {unique}");
        db.AddRange(org, actor, node);
        await db.SaveChangesAsync();

        var authorization = new NodeAuthorizationService(db);
        var mutationLock = new InventoryMutationLock(db);
        var audit = new InventoryAuditService(db, authorization);
        var graph = new InventoryGraphService(db, authorization, mutationLock, audit);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, subject),
            new Claim(ClaimTypes.Role, "SystemAdmin")
        ], "public-status-test"));

        var statusChange = await graph.SetStatusSourceAsync(principal, node.Id, "Manual", Guid.Empty,
            (short)HealthStatus.Degraded, default);
        Assert.Equal(InventoryResultCode.Success, statusChange.Code);
        var firstPublication = await db.DispatchControlRecords.SingleAsync(record =>
            record.DeduplicationKey == "public-status" && record.ProcessingStatus == DispatchProcessingStatus.Pending);
        Assert.Contains("effective-status-changed", firstPublication.Payload);

        var nodes = new InventoryNodeService(db, authorization, mutationLock, audit,
            new InventoryProfileService(db, authorization, mutationLock, audit),
            new InventoryTaxonomyService(db, authorization, mutationLock, audit), graph);
        var visibilityChange = await nodes.SetVisibilityAsync(principal, node.Id, (short)VisibilityTier.Internal, default);
        Assert.Equal(InventoryResultCode.Success, visibilityChange.Code);
        await db.Entry(firstPublication).ReloadAsync();
        var publications = await db.DispatchControlRecords.Where(record =>
            record.DeduplicationKey == "public-status" && record.ProcessingStatus == DispatchProcessingStatus.Pending)
            .ToListAsync();
        var pendingPublication = Assert.Single(publications);
        Assert.Equal(firstPublication.Id, pendingPublication.Id);
        Assert.Contains("public-inventory-changed", pendingPublication.Payload);

        var outputDirectory = Path.Combine(Path.GetTempPath(), $"accord-public-status-{unique}");
        Directory.CreateDirectory(outputDirectory);
        var artifactPath = Path.Combine(outputDirectory, "index.html");
        await File.WriteAllTextAsync(artifactPath, "last-good-artifact");
        try
        {
            var store = new FailOnceArtifactStore(new AtomicFilePublicStatusArtifactStore(
                new PublicStatusOutputOptions(outputDirectory)));
            var processor = new PublicStatusPublicationProcessor(db, new PublicStatusSnapshotService(db),
                new PublicStatusHtmlRenderer(), store);
            var (schemaStatus, lease) = await new InventorySchemaCoordinator(ConnectionString).TryEnterAsync(default);
            Assert.Equal(InventorySchemaState.Current, schemaStatus.State);
            Assert.NotNull(lease);
            await using var schemaLease = lease;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var stopwatch = Stopwatch.StartNew();
            await Assert.ThrowsAsync<IOException>(() => processor.ProcessAsync(timeout.Token));
            Assert.Equal("last-good-artifact", await File.ReadAllTextAsync(artifactPath));

            await processor.ProcessAsync(timeout.Token);
            stopwatch.Stop();
            var published = await File.ReadAllTextAsync(artifactPath);
            Assert.DoesNotContain(node.PublicDisplayName!, published);
            Assert.DoesNotContain(node.Name, published);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(60));
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task PublicationIntentRollsBackWithFailedStatusMutation()
    {
        var unique = Guid.NewGuid().ToString("N");
        var orgId = Guid.NewGuid();
        var subject = Guid.NewGuid().ToString();
        var actor = new User { DisplayName = $"Rollback actor {unique}", ExternalSubjectId = subject };
        var node = NewNode(orgId, $"Rollback internal {unique}", VisibilityTier.Public,
            EnvironmentType.Prod, LifecycleStage.Active, $"Rollback public {unique}");
        await using (var setup = CreateContext())
        {
            setup.AddRange(new OrgUnit { Id = orgId, Name = $"Rollback org {unique}" }, actor, node);
            await setup.SaveChangesAsync();
        }

        await using var baseline = CreateContext();
        var jobsBefore = await baseline.DispatchControlRecords.AsNoTracking()
            .Where(record => record.DeduplicationKey == "public-status")
            .OrderBy(record => record.Id)
            .Select(record => new { record.Id, record.Payload, record.ProcessingStatus })
            .ToListAsync();

        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql(ConnectionString)
            .AddInterceptors(new FailOnEffectiveStatusSave())
            .Options;
        await using (var failing = new InventoryDbContext(options))
        {
            var authorization = new NodeAuthorizationService(failing);
            var graph = new InventoryGraphService(failing, authorization, new InventoryMutationLock(failing),
                new InventoryAuditService(failing, authorization));
            var principal = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, subject),
                new Claim(ClaimTypes.Role, "SystemAdmin")
            ], "public-status-rollback-test"));
            await Assert.ThrowsAsync<EffectiveStatusWriteFailedException>(() => graph.SetStatusSourceAsync(
                principal, node.Id, "Manual", Guid.Empty, (short)HealthStatus.Outage, default));
        }

        await using var verification = CreateContext();
        Assert.False(await verification.NodeStatuses.AnyAsync(status => status.NodeId == node.Id));
        var jobsAfter = await verification.DispatchControlRecords.AsNoTracking()
            .Where(record => record.DeduplicationKey == "public-status")
            .OrderBy(record => record.Id)
            .Select(record => new { record.Id, record.Payload, record.ProcessingStatus })
            .ToListAsync();
        Assert.Equal(jobsBefore, jobsAfter);
    }

    [Fact]
    public void OutputDirectoryCannotBeInsideTheStaticWebRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"accord-public-status-path-{Guid.NewGuid():N}");
        var webRoot = Path.Combine(root, "wwwroot");
        var publicOutput = Path.Combine(webRoot, "public-status");
        var privateOutput = Path.Combine(root, "App_Data", "PublicStatus");

        Assert.Throws<InvalidOperationException>(() =>
            PublicStatusOutputOptions.ResolveOutputDirectory(publicOutput, root, webRoot));
        Assert.Equal(Path.GetFullPath(privateOutput),
            PublicStatusOutputOptions.ResolveOutputDirectory(privateOutput, root, webRoot));
    }

    [Fact]
    public async Task CanceledFileReplacementKeepsThePreviousArtifact()
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"accord-public-status-cancel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);
        var path = Path.Combine(outputDirectory, "index.html");
        await File.WriteAllTextAsync(path, "previous artifact");
        try
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var store = new AtomicFilePublicStatusArtifactStore(new PublicStatusOutputOptions(outputDirectory));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.WriteAsync(
                new PublicStatusArtifact(new string('x', 100_000)),
                cancellation.Token));
            Assert.Equal("previous artifact", await File.ReadAllTextAsync(path));
            Assert.Equal(path, Assert.Single(Directory.GetFiles(outputDirectory)));
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    private static Node NewNode(
        Guid orgId, string name, VisibilityTier visibility, EnvironmentType environment,
        LifecycleStage lifecycle, string? publicDisplayName) => new()
    {
        OrgUnitId = orgId,
        Name = name,
        PublicDisplayName = publicDisplayName,
        ArchitectureLayer = ArchitectureLayer.ApplicationProcess,
        NodeKind = NodeKind.UserApplication,
        Environment = environment,
        LifecycleStage = lifecycle,
        VisibilityTier = visibility,
        CriticalityTier = CriticalityTier.Tier1MissionCritical,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    private static NodeStatus EffectiveStatus(Guid nodeId, HealthStatus status) => new()
    {
        NodeId = nodeId,
        Status = status,
        SourceType = "Effective",
        SourceId = Guid.Empty,
        IsEffective = true,
        EffectiveFrom = DateTimeOffset.UtcNow
    };

    private sealed class FailOnceArtifactStore(IPublicStatusArtifactStore inner) : IPublicStatusArtifactStore
    {
        private int _attempts;

        public Task WriteAsync(PublicStatusArtifact artifact, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _attempts) == 1)
                throw new IOException("Temporary artifact write failure.");
            return inner.WriteAsync(artifact, cancellationToken);
        }
    }

    private sealed class FailOnEffectiveStatusSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<NodeStatus>()
                .Any(entry => entry.State == EntityState.Added && entry.Entity.IsEffective) == true)
                throw new EffectiveStatusWriteFailedException();
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class EffectiveStatusWriteFailedException : Exception;
}
