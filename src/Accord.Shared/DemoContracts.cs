namespace Accord.Shared;

public sealed record DemoPersona(string Id, string Name, string Role);
public sealed record SignInRequest(string PersonaId);
public sealed record DemoSession(string Name, string Role);
