namespace Accord.Shared;

public sealed record DemoPersona(string Id, string Name, string Role);
public sealed record SignInRequest(string PersonaId);
public sealed record DemoSession(string Name, string Role);
public sealed record DemoService(Guid Id, string Name, string Kind, string DirectStatus, string EffectiveStatus);
public sealed record DemoEdge(Guid SourceId, Guid TargetId, string Severity);
public sealed record DemoIncident(Guid Id, Guid NodeId, string Title, string Severity,
    DateTimeOffset CreatedAt, string CreatedBy, DateTimeOffset? ResolvedAt, string? ResolvedBy);
public sealed record DemoStatus(bool OutageActive, IReadOnlyList<DemoService> Services, IReadOnlyList<DemoEdge> Edges,
    IReadOnlyList<DemoIncident> Incidents);
public sealed record CreateDemoServiceRequest(string? Name, string? Kind);
public sealed record CreateDemoEdgeRequest(Guid SourceId, Guid TargetId, string? Severity);
public sealed record CreateDemoIncidentRequest(Guid NodeId, string? Title, string? Severity);
