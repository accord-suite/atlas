namespace Accord.Domain.Inventory;

public enum OutageType : short { Planned = 1, Unplanned = 2 }
public enum IncidentSeverity : short { Minor = 1, Moderate = 2, Major = 3 }
public enum IncidentFrequency : short { Rare = 1, Intermittent = 2, Frequent = 3 }
public enum HealthCheckResult : short { Pass = 1, Fail = 2 }
public enum DispatchProcessingStatus : short { Pending = 0, Processing = 1, Completed = 2, DeadLetter = 3 }
public enum NotificationDeliveryStatus : short { Pending = 0, Sent = 1, Failed = 2, Skipped = 3 }
public enum NotificationChannel : short { Email = 1, InApp = 2 }

public class Outage : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public OutageType Type { get; set; }
    public IncidentSeverity Severity { get; set; }
    public IncidentFrequency Frequency { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public uint RowVersion { get; set; }
}

public class OutageComponent
{
    public Guid OutageId { get; set; }
    public Guid NodeId { get; set; }
}

public class OutageUpdate
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid OutageId { get; set; }
    public string Message { get; set; } = "";
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class OutageImpactSnapshot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid OutageId { get; set; }
    public Guid RootNodeId { get; set; }
    public Guid ImpactedNodeId { get; set; }
    public HealthStatus Status { get; set; }
    public int HopDistance { get; set; }
    public bool IsNotActuallyAffected { get; set; }
    public DateTimeOffset? CorrectedAt { get; set; }
    public Guid? CorrectedByUserId { get; set; }
}

public class OutageHealthCheckRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid OutageId { get; set; }
    public Guid NodeId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
}

public class OutageHealthCheckResponse
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RequestId { get; set; }
    public Guid RespondedByUserId { get; set; }
    public HealthCheckResult Result { get; set; }
    public string? Comments { get; set; }
    public DateTimeOffset RespondedAt { get; set; }
    public uint RowVersion { get; set; }
}

public class DispatchControlRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string EventType { get; set; } = "";
    public Guid AggregateId { get; set; }
    public string Payload { get; set; } = "{}";
    public string? DeduplicationKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DispatchProcessingStatus ProcessingStatus { get; set; }
    public int AttemptCount { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? ProcessingStartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastError { get; set; }
}

public class NodeNotificationSubscription
{
    public Guid NodeId { get; set; }
    public Guid UserId { get; set; }
    public bool OutageEmailEnabled { get; set; } = true;
    public bool HealthCheckEmailEnabled { get; set; } = true;
}

public class OutageMute
{
    public Guid OutageId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset? MutedUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class NotificationLog
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid DispatchControlRecordId { get; set; }
    public Guid RecipientUserId { get; set; }
    public short Channel { get; set; }
    public NotificationDeliveryStatus Status { get; set; }
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}
