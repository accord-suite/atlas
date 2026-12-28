namespace Accord.Shared.Inventory;

public sealed record NotificationPreferenceResponse(
    Guid NodeId, bool OutageEmailEnabled, bool HealthCheckEmailEnabled);

public sealed record UpdateNotificationPreferenceRequest(
    bool OutageEmailEnabled, bool HealthCheckEmailEnabled);

public sealed record MuteOutageNotificationsRequest(DateTimeOffset? MutedUntil);

public sealed record MuteOutageNotificationsResponse(Guid OutageId, DateTimeOffset? MutedUntil);
public sealed record OutageMuteStateResponse(Guid OutageId, bool IsMuted, DateTimeOffset? MutedUntil);
