# Accord development demo

This repository contains an initial .NET 10 Blazor WebAssembly and ASP.NET Core
demo. It is not the completed Accord product. It demonstrates local persona
impersonation, a PostgreSQL-backed demo dependency graph, and role-gated
incidents. Demo data is shared by local sessions and persists between restarts.

See the [development plan](docs/development-plan.md) for the proposed order
of remaining work and release prerequisites.

## Run

Install the .NET 10 SDK (or a newer SDK able to target .NET 10) and PostgreSQL
16 or later. Create a dedicated empty demo database and user. Run the schema
script once using an account authorized to create tables:

```powershell
psql -h 127.0.0.1 -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -f db-init\001-demo.sql
psql -h 127.0.0.1 -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -f db-init\002-demo-outages.sql
psql -h 127.0.0.1 -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -f db-init\003-demo-version.sql
psql -h 127.0.0.1 -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -f db-init\004-demo-rbac.sql
psql -h 127.0.0.1 -U accord_demo -d accord_demo -v ON_ERROR_STOP=1 -f db-init\005-demo-incident-updates.sql
```

If the database was already initialized with `001-demo.sql`, apply only
the remaining scripts once in order; they preserve existing demo data. The
RBAC upgrade cannot infer ownership for services created before it: a demo
SystemAdmin must explicitly grant the partner group access to those services.

Set the connection string in your environment, using the credentials and port
for that database. Do not commit credentials. Then start the API:

```powershell
$env:ConnectionStrings__Demo = 'Host=127.0.0.1;Database=accord_demo;Username=accord_demo;Password=<password>'
dotnet run --project src\Accord.Api
```

Open [http://127.0.0.1:5187](http://127.0.0.1:5187), choose a demo persona, and
sign in. SystemAdmin and IncidentAdmin can declare or resolve the example
outage; the ServiceDesk persona has read-only access. Sign out to switch personas.
SystemAdmin and FederatedPartner personas can register demo services and add
hard or soft provider-to-consumer dependencies. The server rejects duplicate,
cyclic, and backwards-layer dependencies. A simulated database outage propagates
through the graph, capped at degraded across soft edges. Incident administrators
can also declare and resolve overlapping degraded or outage incidents on any
demo service. The dashboard shows all active and the 20 most recently resolved
incidents.
Incident administrators can add timestamped updates to active incidents;
readers can view updates only for incidents on services they can read.
All demo services are restricted by default. The seeded services give the demo
partner group reference access; the partner group owns services it registers.
Owners can manage that group's Reference, Read, Write, or Owner access. A
reference-only response contains only the ID, name, kind, and effective status;
creating a dependency requires reference access to its provider and write
access to its consumer.
The dashboard refreshes every 30 seconds while visible and immediately when
the browser tab regains focus.
The demo service-desk triage view at `/triage` supports searching service
names, kinds, and statuses; owner/contact and ticket-routing fields are not
implemented.
Local `/health/live` and `/health/ready` endpoints report process liveness and
database/schema readiness respectively.
To exercise the API checks while the application is running:

```powershell
.\tests\demo-smoke.ps1
```

For the restart/persistence check, stop the application first and run
`.\tests\persistence-smoke.ps1` with `ConnectionStrings__Demo` set. Both
scripts create synthetic records in the dedicated demo database.

For the browser regression checks, install Node.js 20+ and a Chromium-based
browser, start the demo against a dedicated test database, then run:

```powershell
Push-Location tests
npm ci
npm run ui-smoke
Pop-Location
```

The browser check uses Microsoft Edge by default. Set `ACCORD_BROWSER_CHANNEL`
to another installed Playwright-supported channel, or `ACCORD_BROWSER_PATH`
to a browser executable. The check creates a synthetic service and incident
and resolves the incident.

## Inventory foundation

The inventory foundation introduces a separate domain model and PostgreSQL
schema. It is not yet connected to the demo UI or used for authorization; those
workflows are subsequent steps in the development plan. The new schema is
additive: existing `demo_*` tables and data are left unchanged and are not
automatically imported into inventory.

An authorized DBA can apply `db-init\006-inventory.sql` to an empty dedicated
database or a database already containing the version-5 demo schema. The script
is idempotent and does not require the demo scripts. Take and verify a backup
first; see [inventory database operations](docs/inventory-database-operations.md)
for upgrade, recovery, and dedicated PostgreSQL test instructions. The API
does not apply inventory migrations at startup.

## Safety and scope

This is **not real authentication**. Anyone who can access the local machine
can assume any persona. The host refuses to run outside `Development`, listens
only on IPv4 loopback, checks the host and POST origin, and uses a same-site
HTTP-only cookie. Do not expose it through a proxy or use real or sensitive
data. HTTP is used only for the loopback demo.

The demo graph and incident workflow do not implement the full inventory
and outage requirements. The script creates separate demo tables; it is not the
production schema, and the API never creates or migrates tables at runtime.
Entra ID, the full multi-group and visibility-tier authorization model, production
deployment, and the remaining requirements in `docs` are not implemented.
Production authentication and server-side authorization must be implemented
before this application can be deployed or used with institutional data.
