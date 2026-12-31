using System.Security.Claims;
using Accord.Shared;

namespace Accord.Api.Core.Services;

public class DemoSessionService
{
    private static readonly DemoPersona[] Personas =
    [
        new("admin", "Demo System Administrator", "SystemAdmin"),
        new("analyst", "Demo IT Analyst", "ITAnalyst"),
        new("incident", "Demo Incident Administrator", "IncidentAdmin"),
        new("desk", "Demo Service Desk", "ServiceDesk"),
        new("partner", "Demo Federated Partner", "FederatedPartner")
    ];

    public virtual IReadOnlyList<DemoPersona> GetPersonas() => Personas;

    public virtual DemoPersona? FindPersona(string? id) => Personas.FirstOrDefault(persona => persona.Id == id);

    public virtual DemoSession GetSession(ClaimsPrincipal user) =>
        new(user.Identity!.Name!, user.FindFirst(ClaimTypes.Role)?.Value!);
}
