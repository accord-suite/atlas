using System.Text.Json.Serialization;

namespace Accord.Shared;

public sealed record DemoPersona(string Id, string Name, string Role);
public sealed record SignInRequest(string PersonaId);
public sealed record DemoSession(string Name, string Role);
public sealed record DemoService(Guid Id, string Name, string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DirectStatus,
    string EffectiveStatus,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccessLevel);
public sealed record DemoEdge(Guid SourceId, Guid TargetId, string Severity);
public sealed record DemoIncident(Guid Id, Guid NodeId, string Title, string Severity,
    DateTimeOffset CreatedAt, string CreatedBy, DateTimeOffset? ResolvedAt, string? ResolvedBy);
public sealed record DemoStatus(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? OutageActive,
    IReadOnlyList<DemoService> Services, IReadOnlyList<DemoEdge> Edges,
    IReadOnlyList<DemoIncident> Incidents);
public sealed record CreateDemoServiceRequest(string? Name, string? Kind);
public sealed record CreateDemoEdgeRequest(Guid SourceId, Guid TargetId, string? Severity);
public sealed record CreateDemoIncidentRequest(Guid NodeId, string? Title, string? Severity);
public sealed record SetDemoGroupPermissionRequest(short AccessLevel);
public sealed record CreateDemoIncidentUpdateRequest(string? Message);
public sealed record DemoIncidentUpdateResponse(Guid Id, string Message, DateTimeOffset CreatedAt, string CreatedBy);
