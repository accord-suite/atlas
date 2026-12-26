# Accord development demo

This repository contains an initial .NET 10 Blazor WebAssembly and ASP.NET Core
demo. It is not the completed Accord product. It demonstrates local persona
impersonation, a fixed service-status example, and a role-gated outage toggle.
The example's state is shared by local sessions and lost on restart.

## Run

Install the .NET 10 SDK (or a newer SDK able to target .NET 10), then run:

```powershell
dotnet run --project src\Accord.Api
```

Open [http://127.0.0.1:5187](http://127.0.0.1:5187), choose a demo persona, and
sign in. SystemAdmin and IncidentAdmin can declare or resolve the example
outage; the other personas have read-only access. Sign out to switch personas.
To exercise the API checks while the application is running:

```powershell
.\tests\demo-smoke.ps1
```

## Safety and scope

This is **not real authentication**. Anyone who can access the local machine
can assume any persona. The host refuses to run outside `Development`, listens
only on IPv4 loopback, checks the host and POST origin, and uses a same-site
HTTP-only cookie. Do not expose it through a proxy or use real or sensitive
data. HTTP is used only for the loopback demo.

The fixed examples are not a general dependency graph or outage engine.
PostgreSQL persistence, Entra ID, node-level authorization, production
deployment, and the remaining requirements in `docs` are not implemented.
Production authentication and server-side authorization must be implemented
before this application can be deployed or used with institutional data.
