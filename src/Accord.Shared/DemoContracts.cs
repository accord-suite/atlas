namespace Accord.Shared;

public sealed record DemoPersona(string Id, string Name, string Role);
public sealed record SignInRequest(string PersonaId);
public sealed record DemoSession(string Name, string Role);
public sealed record DemoService(string Name, string Kind, string DirectStatus, string EffectiveStatus);
public sealed record DemoStatus(bool OutageActive, IReadOnlyList<DemoService> Services);
