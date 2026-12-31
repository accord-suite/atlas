namespace Accord.Shared.Inventory;

public sealed record CreateOutageRequest(
    string? Title, string? Description, short Type, short Severity, short Frequency,
    DateTimeOffset StartsAt, DateTimeOffset? EndsAt, IReadOnlyList<Guid>? AffectedNodeIds);
public sealed record OutageIdResponse(Guid Id);

public sealed record UpdateOutageRequest(
    uint? RowVersion, string? Title, string? Description, short? Severity, short? Frequency,
    DateTimeOffset? EndsAt);

public sealed record OutageNodeResponse(
    Guid Id, string Name, string NodeKind, string ImpactStatus, bool IsDirectlyAffected,
    IReadOnlyList<Guid>? RootNodeIds = null, bool CanCorrectImpact = false);

public sealed record OutageUpdateResponse(Guid Id, string Message, DateTimeOffset CreatedAt, string CreatedBy);

public sealed record OutageResponse(
    Guid Id, string Title, string? Description, string Type, string Severity, string Frequency,
    string Status, DateTimeOffset StartsAt, DateTimeOffset? EndsAt, DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt, uint RowVersion, IReadOnlyList<OutageNodeResponse> AffectedNodes,
    IReadOnlyList<OutageUpdateResponse> Updates, DateTimeOffset? ActivatedAt = null);

public sealed record AddOutageUpdateRequest(string? Message);
public sealed record ResolveOutageRequest(uint? RowVersion);

public sealed record OutageHealthCheckRequestResponse(
    Guid Id, Guid OutageId, string OutageTitle, Guid NodeId, string NodeName, DateTimeOffset RequestedAt,
    short? Result, string? Comments, uint? RowVersion, string? RespondedBy = null,
    DateTimeOffset? RespondedAt = null);

public sealed record CreateOutageHealthChecksRequest(IReadOnlyList<Guid>? NodeIds);
public sealed record SubmitOutageHealthCheckResponseRequest(uint? RowVersion, short Result, string? Comments);
public sealed record OutageHealthCheckResponseResult(Guid Id);

public sealed record PreviewMaintenanceRequest(
    IReadOnlyList<Guid>? NodeIds, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

public sealed record MaintenanceConflictResponse(
    Guid OutageId, string Type, DateTimeOffset StartsAt, DateTimeOffset? EndsAt,
    Guid NodeId, string NodeName, string NodeKind);
