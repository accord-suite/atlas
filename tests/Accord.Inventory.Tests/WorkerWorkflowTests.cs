using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using Accord.Api.Core.Services;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Accord.Worker;
using Accord.Worker.Email;
using Accord.Worker.Notifications;
using Accord.Worker.PublicStatus;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Accord.Inventory.Tests;

[CollectionDefinition("Dispatch worker", DisableParallelization = true)]
public sealed class DispatchWorkerCollection;

[Collection("Dispatch worker")]
public sealed class WorkerWorkflowTests
{
    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("ConnectionStrings__InventoryTest")
        ?? throw new InvalidOperationException("Set ConnectionStrings__InventoryTest to a dedicated, initialized test database.");

    private static InventoryDbContext CreateContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql(ConnectionString)
            .AddInterceptors(interceptors)
            .Options;
        return new InventoryDbContext(options);
    }

    private static ClaimsPrincipal Principal(string subject, string role = "SystemAdmin") =>
        new(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, subject),
            new Claim(ClaimTypes.Role, role)
        ], "worker-test"));

    private static InventoryIncidentService Incidents(InventoryDbContext db)
    {
        var authorization = new NodeAuthorizationService(db);
        var audit = new InventoryAuditService(db, authorization);
        return new(db, authorization, new InventoryGraphService(
            db, authorization, new InventoryMutationLock(db), audit), new InventoryMutationLock(db), audit);
    }

    [Fact]
    public async Task OutageAndDispatchInsertRollbackTogetherWhenDispatchPersistenceFails()
    {
        var title = $"Atomic dispatch {Guid.NewGuid():N}";
        var interceptor = new FailWhenDispatchRecordIsSaved();
        await using var db = CreateContext(interceptor);
        var org = new OrgUnit { Name = $"Atomic dispatch org {Guid.NewGuid():N}" };
        var subject = Guid.NewGuid().ToString();
        var actor = new User { DisplayName = "Atomic dispatch actor", ExternalSubjectId = subject };
        var node = NewNode(org.Id, "Atomic dispatch node");
        db.AddRange(org, actor, node);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<DispatchWriteFailedException>(() =>
            Incidents(db).CreateAsync(Principal(subject),
                new(title, null, (short)OutageType.Unplanned, (short)IncidentSeverity.Moderate,
                    (short)IncidentFrequency.Rare, DateTimeOffset.UtcNow.AddMinutes(-1), null, [node.Id]),
                CancellationToken.None));

        db.ChangeTracker.Clear();
        Assert.False(await db.Outages.AnyAsync(outage => outage.Title == title));
        Assert.NotNull(interceptor.AggregateId);
        Assert.False(await db.DispatchControlRecords.AnyAsync(record =>
            record.AggregateId == interceptor.AggregateId!.Value));
    }

    [Fact]
    public async Task ConcurrentClaimsAreDisjointAndRetriesRecoverStuckJobs()
    {
        var testId = Guid.NewGuid().ToString("N");
        var createdAt = DateTimeOffset.MinValue.AddDays(1);
        var records = Enumerable.Range(0, 8).Select(index => new DispatchControlRecord
        {
            EventType = $"test.dispatch.{testId}",
            AggregateId = Guid.NewGuid(),
            Payload = "{}",
            CreatedAt = createdAt.AddSeconds(index)
        }).ToList();
        await using (var db = CreateContext())
        {
            db.DispatchControlRecords.AddRange(records);
            await db.SaveChangesAsync();
        }

        var factory = new TestContextFactory(ConnectionString);
        var firstQueue = new DispatchQueue(factory);
        var secondQueue = new DispatchQueue(factory);
        var batches = await Task.WhenAll(
            firstQueue.ClaimBatchAsync(4, CancellationToken.None),
            secondQueue.ClaimBatchAsync(4, CancellationToken.None));
        var ownClaims = batches.SelectMany(batch => batch)
            .Where(record => records.Any(expected => expected.Id == record.Id)).ToList();
        Assert.Equal(records.Count, ownClaims.Count);
        Assert.Equal(records.Count, ownClaims.Select(record => record.Id).Distinct().Count());
        Assert.Equal(records.Count, ownClaims.Count(record => record.ProcessingStatus == DispatchProcessingStatus.Processing));

        var options = new DispatchWorkerOptions
        {
            MaxAttempts = 2,
            BaseRetryDelaySeconds = 1,
            MaxRetryDelaySeconds = 8
        };
        var first = ownClaims[0];
        await firstQueue.FailAsync(first, new InvalidOperationException("temporary failure"), options, default);
        await using (var db = CreateContext())
        {
            var pending = await db.DispatchControlRecords.SingleAsync(record => record.Id == first.Id);
            Assert.Equal(DispatchProcessingStatus.Pending, pending.ProcessingStatus);
            Assert.True(pending.NextAttemptAt > DateTimeOffset.UtcNow);
            Assert.Contains("temporary failure", pending.LastError);
            await db.DispatchControlRecords.Where(record => record.Id == first.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(record => record.NextAttemptAt, DateTimeOffset.UtcNow));
        }

        var retry = Assert.Single(await firstQueue.ClaimBatchAsync(1, default));
        Assert.Equal(first.Id, retry.Id);
        await firstQueue.FailAsync(retry, new InvalidOperationException("permanent failure"), options, default);
        var exhaustedLease = NewDispatch(
            $"test.dispatch.{testId}", Guid.NewGuid(), "{}", DateTimeOffset.MinValue.AddDays(2));
        exhaustedLease.ProcessingStatus = DispatchProcessingStatus.Processing;
        exhaustedLease.AttemptCount = options.MaxAttempts;
        exhaustedLease.ProcessingStartedAt = DateTimeOffset.UtcNow.AddMinutes(-6);
        await using (var db = CreateContext())
        {
            db.DispatchControlRecords.Add(exhaustedLease);
            await db.SaveChangesAsync();
        }
        Assert.True(await firstQueue.ReapExpiredLeasesAsync(options.MaxAttempts, default) >= 1);
        await using (var db = CreateContext())
        {
            var deadLetter = await db.DispatchControlRecords.SingleAsync(record => record.Id == first.Id);
            Assert.Equal(DispatchProcessingStatus.DeadLetter, deadLetter.ProcessingStatus);
            Assert.Null(deadLetter.NextAttemptAt);
            Assert.Equal(DispatchProcessingStatus.DeadLetter,
                await db.DispatchControlRecords.Where(record => record.Id == exhaustedLease.Id)
                    .Select(record => record.ProcessingStatus).SingleAsync());

            var staleId = ownClaims[1].Id;
            await db.DispatchControlRecords.Where(record => record.Id == staleId)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(record => record.ProcessingStartedAt, DateTimeOffset.UtcNow.AddMinutes(-6)));
        }

        var recovered = Assert.Single(await secondQueue.ClaimBatchAsync(1, default));
        Assert.Equal(ownClaims[1].Id, recovered.Id);
        Assert.Equal(2, recovered.AttemptCount);
        Assert.True(recovered.ProcessingStartedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
        await secondQueue.CompleteAsync(recovered.Id, default);
        foreach (var claim in ownClaims.Skip(2))
            await firstQueue.CompleteAsync(claim.Id, default);
    }

    [Fact]
    public async Task NotificationDeliveryConsolidatesDeduplicatesAndHonorsPreferencesAndMutes()
    {
        await using var db = CreateContext();
        var org = new OrgUnit { Name = $"Notification org {Guid.NewGuid():N}" };
        var owner = new User { DisplayName = "Mail recipient", Email = $"recipient-{Guid.NewGuid():N}@example.test" };
        var mutedNode = NewNode(org.Id, "Muted outage node");
        var disabledNode = NewNode(org.Id, "Disabled outage node");
        var retryNode = NewNode(org.Id, "Retry outage node");
        db.AddRange(org, owner, mutedNode, disabledNode, retryNode);
        await db.SaveChangesAsync();
        db.NodeOwners.AddRange(
            new NodeOwner { NodeId = mutedNode.Id, UserId = owner.Id, OwnerType = NodeOwnerType.Technical },
            new NodeOwner { NodeId = disabledNode.Id, UserId = owner.Id, OwnerType = NodeOwnerType.Technical },
            new NodeOwner { NodeId = retryNode.Id, UserId = owner.Id, OwnerType = NodeOwnerType.Technical });
        db.NodeNotificationSubscriptions.AddRange(
            new NodeNotificationSubscription
            {
                NodeId = mutedNode.Id, UserId = owner.Id,
                OutageEmailEnabled = true, HealthCheckEmailEnabled = true
            },
            new NodeNotificationSubscription
            {
                NodeId = disabledNode.Id, UserId = owner.Id,
                OutageEmailEnabled = false, HealthCheckEmailEnabled = true
            });

        var now = DateTimeOffset.UtcNow;
        var mutedOutage = NewOutage(owner.Id, "Muted outage", now);
        var disabledOutage = NewOutage(owner.Id, "Disabled outage", now);
        var retryOutage = NewOutage(owner.Id, "Retry outage", now);
        var healthRequest = new OutageHealthCheckRequest
        {
            OutageId = mutedOutage.Id,
            NodeId = mutedNode.Id,
            RequestedByUserId = owner.Id,
            RequestedAt = now
        };
        var healthResponse = new OutageHealthCheckResponse
        {
            RequestId = healthRequest.Id,
            RespondedByUserId = owner.Id,
            Result = HealthCheckResult.Pass,
            Comments = "Service recovered.",
            RespondedAt = now
        };
        db.AddRange(mutedOutage, disabledOutage, retryOutage, healthRequest);
        db.OutageComponents.AddRange(
            new OutageComponent { OutageId = mutedOutage.Id, NodeId = mutedNode.Id },
            new OutageComponent { OutageId = disabledOutage.Id, NodeId = disabledNode.Id },
            new OutageComponent { OutageId = retryOutage.Id, NodeId = retryNode.Id });
        db.OutageMutes.Add(new OutageMute
        {
            OutageId = mutedOutage.Id,
            UserId = owner.Id,
            CreatedAt = now
        });
        var mutedNotice = NewDispatch("outage.created", mutedOutage.Id, "{}", now);
        var disabledNotice = NewDispatch("outage.created", disabledOutage.Id, "{}", now);
        var healthNotice = NewDispatch("health-check.requested", mutedOutage.Id,
            JsonSerializer.Serialize(new { healthRequest.Id, NodeId = mutedNode.Id }), now);
        var healthResponseNotice = NewDispatch("health-check.responded", mutedOutage.Id,
            JsonSerializer.Serialize(new { requestId = healthRequest.Id, NodeId = mutedNode.Id }), now);
        var retryNotice = NewDispatch("outage.updated", retryOutage.Id, "{}", now);
        db.DispatchControlRecords.AddRange(
            mutedNotice, disabledNotice, healthNotice, healthResponseNotice, retryNotice);
        db.OutageHealthCheckResponses.Add(healthResponse);
        db.OutageImpactSnapshots.AddRange(
            new OutageImpactSnapshot
            {
                OutageId = mutedOutage.Id, RootNodeId = mutedNode.Id,
                ImpactedNodeId = mutedNode.Id, Status = HealthStatus.Degraded
            },
            new OutageImpactSnapshot
            {
                OutageId = disabledOutage.Id, RootNodeId = disabledNode.Id,
                ImpactedNodeId = disabledNode.Id, Status = HealthStatus.Degraded
            },
            new OutageImpactSnapshot
            {
                OutageId = retryOutage.Id, RootNodeId = retryNode.Id,
                ImpactedNodeId = retryNode.Id, Status = HealthStatus.Degraded
            });
        await db.SaveChangesAsync();

        var sender = new RecordingEmailDispatcher();
        var processor = new DispatchNotificationProcessor(db, new NodeAuthorizationService(db), sender);
        await processor.ProcessAsync(mutedNotice, default);
        await processor.ProcessAsync(disabledNotice, default);
        Assert.Empty(sender.Messages);

        await processor.ProcessAsync(healthNotice, default);
        await processor.ProcessAsync(healthNotice, default);
        Assert.Single(sender.Messages);
        Assert.Contains("health check", sender.Messages.Single().Subject, StringComparison.OrdinalIgnoreCase);
        var log = await db.NotificationLogs.SingleAsync(item =>
            item.DispatchControlRecordId == healthNotice.Id && item.RecipientUserId == owner.Id);
        Assert.Equal(NotificationDeliveryStatus.Sent, log.Status);
        Assert.Equal(1, log.AttemptCount);
        Assert.Single(await db.NotificationLogs.Where(item =>
            item.DispatchControlRecordId == healthNotice.Id).ToListAsync());
        await processor.ProcessAsync(healthResponseNotice, default);
        Assert.Equal(2, sender.Messages.Count);
        Assert.Contains("Pass", sender.Messages.Last().Body);
        Assert.Contains("Service recovered.", sender.Messages.Last().Body);

        var flakySender = new FailOnceEmailDispatcher();
        var retryProcessor = new DispatchNotificationProcessor(db, new NodeAuthorizationService(db), flakySender);
        await Assert.ThrowsAsync<InvalidOperationException>(() => retryProcessor.ProcessAsync(retryNotice, default));
        var retryLog = await db.NotificationLogs.SingleAsync(item =>
            item.DispatchControlRecordId == retryNotice.Id && item.RecipientUserId == owner.Id);
        Assert.Equal(NotificationDeliveryStatus.Failed, retryLog.Status);
        Assert.Equal(1, retryLog.AttemptCount);
        await retryProcessor.ProcessAsync(retryNotice, default);
        Assert.Equal(NotificationDeliveryStatus.Sent, retryLog.Status);
        Assert.Equal(2, retryLog.AttemptCount);
        Assert.Equal(2, flakySender.Attempts);
    }

    [Fact]
    public async Task NotificationPreferencesAndMutesRequireReadAccessAndCanBeChanged()
    {
        await using var db = CreateContext();
        var org = new OrgUnit { Name = $"Preference org {Guid.NewGuid():N}" };
        var subject = Guid.NewGuid().ToString();
        var actor = new User { DisplayName = "Preference owner", ExternalSubjectId = subject };
        var outsider = new User { DisplayName = "Preference outsider", ExternalSubjectId = Guid.NewGuid().ToString() };
        var node = NewNode(org.Id, "Preference node");
        db.AddRange(org, actor, outsider, node);
        await db.SaveChangesAsync();
        db.NodeOwners.Add(new NodeOwner
        {
            NodeId = node.Id, UserId = actor.Id, OwnerType = NodeOwnerType.Technical
        });
        var outage = NewOutage(actor.Id, "Preference outage", DateTimeOffset.UtcNow);
        db.AddRange(outage, new OutageComponent { OutageId = outage.Id, NodeId = node.Id });
        await db.SaveChangesAsync();
        var service = new InventoryNotificationPreferenceService(db, new NodeAuthorizationService(db));
        var principal = Principal(subject, "FederatedPartner");

        var initial = await service.GetAsync(principal, node.Id, default);
        Assert.Equal(InventoryResultCode.Success, initial.Code);
        Assert.True(initial.Preference!.OutageEmailEnabled);
        Assert.True(initial.Preference.HealthCheckEmailEnabled);
        var updated = await service.UpdateAsync(principal, node.Id, new(false, true), default);
        Assert.Equal(InventoryResultCode.Success, updated.Code);
        Assert.False(updated.Preference!.OutageEmailEnabled);
        Assert.True(updated.Preference.HealthCheckEmailEnabled);
        Assert.Equal(InventoryResultCode.Forbidden,
            (await service.GetAsync(Principal(outsider.ExternalSubjectId!, "FederatedPartner"), node.Id, default)).Code);

        var expiresAt = DateTimeOffset.UtcNow.AddHours(2);
        var muted = await service.MuteOutageAsync(principal, outage.Id,
            new MuteOutageNotificationsRequest(expiresAt), default);
        Assert.Equal(InventoryResultCode.Success, muted.Code);
        var storedExpiry = (await db.OutageMutes.SingleAsync(mute =>
            mute.OutageId == outage.Id && mute.UserId == actor.Id)).MutedUntil!.Value;
        Assert.InRange(Math.Abs((storedExpiry - expiresAt).TotalMilliseconds), 0, 1);
        Assert.Equal(InventoryResultCode.Invalid,
            (await service.MuteOutageAsync(principal, outage.Id,
                new MuteOutageNotificationsRequest(DateTimeOffset.UtcNow.AddSeconds(-1)), default)).Code);
        Assert.Equal(InventoryResultCode.Success,
            (await service.UnmuteOutageAsync(principal, outage.Id, default)).Code);
        Assert.False(await db.OutageMutes.AnyAsync(mute => mute.OutageId == outage.Id && mute.UserId == actor.Id));
    }

    [Fact]
    public async Task BackgroundWorkerDispatchesWithinTheDocumentedSixtySecondTarget()
    {
        var startedAt = DateTimeOffset.UtcNow;
        var (record, db) = await CreateNotificationFixtureAsync(startedAt);
        await using (db)
        {
            var sender = new RecordingEmailDispatcher();
            var factory = new TestContextFactory(ConnectionString);
            using var services = new ServiceCollection()
                .AddLogging()
                .AddSingleton<IDbContextFactory<InventoryDbContext>>(factory)
                .AddScoped(_ => factory.CreateDbContext())
                .AddScoped<DispatchQueue>()
                .AddScoped<NodeAuthorizationService>()
                .AddScoped<DispatchNotificationProcessor>()
                .AddScoped<PublicStatusSnapshotService>()
                .AddScoped<PublicStatusPublicationProcessor>()
                .AddScoped<DispatchRecordProcessor>()
                .AddSingleton<PublicStatusHtmlRenderer>()
                .AddSingleton<IPublicStatusArtifactStore, RecordingPublicStatusArtifactStore>()
                .AddSingleton<IEmailDispatcher>(sender)
                .BuildServiceProvider();
            var service = new DispatchBackgroundService(
                services.GetRequiredService<IServiceScopeFactory>(),
                new InventorySchemaCoordinator(ConnectionString),
                Options.Create(new DispatchWorkerOptions { BatchSize = 20, PollIntervalSeconds = 1 }),
                services.GetRequiredService<ILogger<DispatchBackgroundService>>());
            await service.StartAsync(CancellationToken.None);
            try
            {
                var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
                var delivered = false;
                while (DateTimeOffset.UtcNow < deadline)
                {
                    await using var check = await factory.CreateDbContextAsync();
                    var completed = await check.DispatchControlRecords.Where(item => item.Id == record.Id)
                        .Select(item => item.ProcessingStatus).SingleAsync() == DispatchProcessingStatus.Completed;
                    delivered = await check.NotificationLogs.AnyAsync(item =>
                        item.DispatchControlRecordId == record.Id && item.Status == NotificationDeliveryStatus.Sent);
                    if (completed && delivered)
                        break;
                    await Task.Delay(100);
                }
                Assert.True(DateTimeOffset.UtcNow - startedAt < TimeSpan.FromSeconds(60));
                Assert.True(delivered, "The worker did not deliver the notification.");
            }
            finally
            {
                await service.StopAsync(CancellationToken.None);
            }
        }
        await using var verification = CreateContext();
        Assert.Equal(DispatchProcessingStatus.Completed,
            await verification.DispatchControlRecords.Where(item => item.Id == record.Id)
                .Select(item => item.ProcessingStatus).SingleAsync());
    }

    [Fact]
    public async Task ScheduledOutagesTransitionTransactionallyWithTheConfiguredAuditActor()
    {
        await using var db = CreateContext();
        var org = new OrgUnit { Name = $"Scheduled outage org {Guid.NewGuid():N}" };
        var actor = new User { DisplayName = "Scheduled outage worker" };
        var startingNode = NewNode(org.Id, "Scheduled start node");
        var endingNode = NewNode(org.Id, "Scheduled end node");
        db.AddRange(org, actor, startingNode, endingNode);
        await db.SaveChangesAsync();
        var now = DateTimeOffset.UtcNow;
        var starting = NewOutage(actor.Id, "Due start", now.AddMinutes(-2));
        starting.ActivatedAt = null;
        starting.EndsAt = now.AddHours(1);
        var ending = NewOutage(actor.Id, "Due end", now.AddHours(-2));
        ending.ActivatedAt = now.AddHours(-2);
        ending.EndsAt = now.AddMinutes(-1);
        ending.ResolvedAt = null;
        db.AddRange(starting, ending);
        db.OutageComponents.AddRange(
            new OutageComponent { OutageId = starting.Id, NodeId = startingNode.Id },
            new OutageComponent { OutageId = ending.Id, NodeId = endingNode.Id });
        db.NodeStatuses.Add(new NodeStatus
        {
            NodeId = endingNode.Id,
            Status = HealthStatus.Degraded,
            SourceType = "Outage",
            SourceId = ending.Id,
            IsEffective = false,
            EffectiveFrom = now.AddHours(-2)
        });
        await db.SaveChangesAsync();

        var incidents = Incidents(db);
        Assert.Equal(2, await incidents.ProcessScheduledOutagesAsync(actor.Id, default));
        db.ChangeTracker.Clear();
        var started = await db.Outages.SingleAsync(item => item.Id == starting.Id);
        var resolved = await db.Outages.SingleAsync(item => item.Id == ending.Id);
        Assert.NotNull(started.ActivatedAt);
        Assert.NotNull(resolved.ResolvedAt);
        Assert.Equal(HealthStatus.Degraded, await EffectiveStatusAsync(db, startingNode.Id));
        Assert.Equal(HealthStatus.Healthy, await EffectiveStatusAsync(db, endingNode.Id));
        Assert.Equal(2, await db.InventoryAuditRecords.CountAsync(record =>
            record.ActorUserId == actor.Id && (record.Action == "outage.auto-start" ||
                                               record.Action == "outage.auto-resolve")));
        Assert.Equal(2, await db.DispatchControlRecords.CountAsync(record =>
            record.AggregateId == starting.Id || record.AggregateId == ending.Id));
        Assert.Equal(0, await incidents.ProcessScheduledOutagesAsync(actor.Id, default));
        Assert.Equal(2, await db.DispatchControlRecords.CountAsync(record =>
            record.AggregateId == starting.Id || record.AggregateId == ending.Id));
    }

    private static async Task<(DispatchControlRecord Record, InventoryDbContext Context)> CreateNotificationFixtureAsync(
        DateTimeOffset createdAt)
    {
        var db = CreateContext();
        var staleOutageIds = await db.Outages.Where(outage => outage.Title == "P-04 worker latency target")
            .Select(outage => outage.Id).ToListAsync();
        await db.DispatchControlRecords.Where(record => staleOutageIds.Contains(record.AggregateId) &&
                record.ProcessingStatus == DispatchProcessingStatus.Processing)
            .ExecuteUpdateAsync(update => update.SetProperty(record =>
                record.ProcessingStartedAt, DateTimeOffset.UtcNow.AddMinutes(-6)));
        var org = new OrgUnit { Name = $"Latency org {Guid.NewGuid():N}" };
        var owner = new User { DisplayName = "Latency recipient", Email = $"latency-{Guid.NewGuid():N}@example.test" };
        var node = NewNode(org.Id, "Latency node");
        db.AddRange(org, owner, node);
        await db.SaveChangesAsync();
        db.NodeOwners.Add(new NodeOwner
        {
            NodeId = node.Id, UserId = owner.Id, OwnerType = NodeOwnerType.Technical
        });
        var outage = NewOutage(owner.Id, "P-04 worker latency target", createdAt);
        var record = NewDispatch("outage.created", outage.Id, "{}", createdAt);
        db.AddRange(outage, record, new OutageComponent { OutageId = outage.Id, NodeId = node.Id },
            new OutageImpactSnapshot
        {
            OutageId = outage.Id, RootNodeId = node.Id, ImpactedNodeId = node.Id, Status = HealthStatus.Degraded
        });
        await db.SaveChangesAsync();
        return (record, db);
    }

    private static Outage NewOutage(Guid actorId, string title, DateTimeOffset startsAt)
    {
        var outage = new Outage
        {
            Title = title,
            Type = OutageType.Unplanned,
            Severity = IncidentSeverity.Moderate,
            Frequency = IncidentFrequency.Rare,
            StartsAt = startsAt,
            ActivatedAt = startsAt,
            CreatedByUserId = actorId,
            CreatedAt = startsAt
        };
        return outage;
    }

    private static DispatchControlRecord NewDispatch(
        string eventType, Guid aggregateId, string payload, DateTimeOffset createdAt) => new()
    {
        EventType = eventType,
        AggregateId = aggregateId,
        Payload = payload,
        CreatedAt = createdAt
    };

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

    private static async Task<HealthStatus> EffectiveStatusAsync(InventoryDbContext db, Guid nodeId) =>
        await db.NodeStatuses.Where(status => status.NodeId == nodeId &&
                status.IsEffective && status.EffectiveTo == null)
            .Select(status => (HealthStatus?)status.Status).SingleOrDefaultAsync() ?? HealthStatus.Healthy;

    private sealed class TestContextFactory(string connectionString) : IDbContextFactory<InventoryDbContext>
    {
        public InventoryDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(connectionString).Options);

        public Task<InventoryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }

    private sealed class RecordingEmailDispatcher : IEmailDispatcher
    {
        private readonly ConcurrentQueue<EmailMessage> messages = new();

        public IReadOnlyCollection<EmailMessage> Messages => messages.ToArray();

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            messages.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FailOnceEmailDispatcher : IEmailDispatcher
    {
        public int Attempts { get; private set; }

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Attempts++;
            if (Attempts == 1) throw new InvalidOperationException("Temporary SMTP failure.");
            return Task.CompletedTask;
        }
    }

    private sealed class FailWhenDispatchRecordIsSaved : SaveChangesInterceptor
    {
        public Guid? AggregateId { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var record = eventData.Context?.ChangeTracker.Entries<DispatchControlRecord>()
                .SingleOrDefault(entry => entry.State == EntityState.Added);
            if (record is not null)
            {
                AggregateId = record.Entity.AggregateId;
                throw new DispatchWriteFailedException();
            }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class RecordingPublicStatusArtifactStore : IPublicStatusArtifactStore
    {
        public Task WriteAsync(PublicStatusArtifact artifact, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class DispatchWriteFailedException : Exception;
}
