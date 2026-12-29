# Accord development demo

This repository contains an initial .NET 10 Blazor WebAssembly and ASP.NET Core
demo. It is not the completed Accord product. It demonstrates local persona
impersonation, a PostgreSQL-backed demo dependency graph, and role-gated
incidents. Demo data is shared by local sessions and persists between restarts.

See the [development plan](docs/development-plan.md) for the proposed order
of remaining work and release prerequisites.

## Run the Docker demo

With Docker Compose installed, run the [example stack](compose.example.yml)
from a complete repository checkout, not a standalone copy of the Compose
file. The database initialization scripts and persona fixture are required:

```bash
docker compose -f compose.example.yml up -d
```

Open [Accord](http://127.0.0.1:5187) and [Mailpit](http://127.0.0.1:8025).
The stack uses `thestamp/accord-api`, `thestamp/accord-web`, and
`thestamp/accord-worker` with the `latest-main` tag, plus PostgreSQL and
Mailpit. Those application images must first have been published to Docker Hub.
On the first start, it initializes the database with fictional demo personas;
the demo administrator owns the internal example application and has an
`@example.test` address for notification testing. Mailpit captures mail rather
than delivering it externally.

**Use fictional data only.** This example has a publicly known database
password, demo persona impersonation, and a privileged demo migration
connection. It is not production-ready. Database and public-status data use
named volumes; initialization scripts run only when the database volume is
first created. Back up existing data and follow the
[upgrade instructions](docs/inventory-database-operations.md) when updating
images. The Compose file uses initialization scripts from this checkout.
If database initialization fails, inspect the first error in
`docker compose -f compose.example.yml logs db`. PostgreSQL runs initialization
scripts only for an empty volume; restarting will not finish an interrupted initialization.
Restore a verified backup, or recreate the database volume only after
confirming its contents are disposable. The database health check indicates
PostgreSQL availability; check `/health/ready` for application schema readiness.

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

Initialize the inventory schema as described below, then set both connection
strings in your environment using the appropriate credentials and port. Do
not commit credentials. Then start the API:

```powershell
$env:ConnectionStrings__Demo = 'Host=127.0.0.1;Database=accord_demo;Username=accord_demo;Password=<password>'
$env:ConnectionStrings__Inventory = 'Host=127.0.0.1;Database=accord_demo;Username=accord_demo;Password=<password>'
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

## Inventory workflows

The inventory foundation introduces a separate domain model and PostgreSQL
schema, authorized inventory API, and an inventory UI at `/inventory`. The
dashboard and triage continue to use separate demo data; existing `demo_*`
data is not automatically imported into inventory.

An authorized DBA can apply `db-init\006-inventory.sql` through
`db-init\020-component-catalog.sql` in order to an empty dedicated
database or a database containing the version-5 demo schema. The inventory
scripts are idempotent and do not require the demo scripts. Take and verify a
backup first; see [inventory database operations](docs/inventory-database-operations.md)
for upgrade, recovery, and dedicated PostgreSQL test instructions. The API
does not apply inventory migrations at startup. An explicitly enabled,
development-only update page can apply them after a demo SystemAdmin attests
to a backup; see [inventory database operations](docs/inventory-database-operations.md#development-only-update-page).
Demo personas are not authentication: use this feature only with fictional
data in an isolated environment.

The worker writes the generated public-status HTML to the private
`src/Accord.Api/App_Data/PublicStatus` folder by default. The app review page
renders the sanitized status data through an authenticated JSON endpoint; the
HTML artifact is not served from the web root. External static-site publishing
is a deferred follow-up. A separately deployed worker must set
`PublicStatus__OutputDirectory` to an absolute writable private folder.

To exercise inventory endpoints locally, set `ConnectionStrings__Inventory`
to an initialized inventory database in addition to `ConnectionStrings__Demo`.
For a **disposable fictional-data database only**, apply
`tests\fixtures\inventory-personas.sql` once after the inventory script. The
fixture maps the existing demo personas to inventory users and assigns the
partner to two groups. It is not a provisioning mechanism and must not be used
with institutional data. Start the API and run `.\tests\inventory-api-smoke.ps1`
against a fresh fixture; the smoke test modifies its records.
For the inventory browser smoke check, also apply
`tests\fixtures\inventory-display.sql` once to the disposable test database,
which adds fictional taxonomy examples rather than official framework values,
then run `node tests\inventory-ui-smoke.cjs` with the application running and
the browser dependencies described above.

On Linux, `tests/run-inventory-container-smoke.sh` runs this workflow against
a disposable PostgreSQL 16 Docker container and an API in a separate network
namespace. It requires the local `postgres:16` image, Docker, `unshare`, `ip`,
`curl`, restored .NET dependencies, and the browser dependencies above. The
container has no network access or published port; its test data and anonymous
volume are removed afterward. User namespaces must be enabled. Set
`ACCORD_BROWSER_PATH` or `ACCORD_BROWSER_CHANNEL` as needed for the browser;
some Chromium installations require a wrapper configured for the isolated
namespace. Use fictional data only.
Pass `--dependency-map` to run the focused map browser checks instead of the
full inventory workflow, or `--update` to exercise the update page and EF
migrations against an older disposable schema.

## Container publishing

The [container workflow](.github/workflows/publish-containers.yml) builds and
pushes separate API, web, and worker images to Docker Hub on each branch push.
It also rebuilds every branch tip nightly at 03:00 UTC, pulling fresh base
images without using the build cache. GitHub runs scheduled workflows from the
default branch, so the workflow must exist there for nightly builds. Each
branch must contain the Dockerfiles; missing files fail that branch's build.
The nightly matrix supports up to 256 branches.

Configure these GitHub Actions repository variables and secrets:

| Name | Type | Purpose |
| --- | --- | --- |
| `DOCKERHUB_NAMESPACE` | Variable | Docker Hub user or organization (defaults to `thestamp`) |
| `DOCKERHUB_IMAGE` | Variable | Lowercase image-name prefix (defaults to `accord`) |
| `DOCKERHUB_USERNAME` | Variable | Docker Hub account used to authenticate |
| `DOCKERHUB_TOKEN` | Secret | Docker Hub access token with push access to the three repositories |

For example, the API image is `namespace/accord-api`; the other repositories
end in `-web` and `-worker`. Each image gets a branch tag such as
`latest-main` or `latest-feature-initial` and a commit tag such as
`latest-0123456789ab` using the first 12 commit characters. A push builds its
tip commit, and an older build does not intentionally replace a newer branch
tip. Branches whose normalized tags collide fail rather than overwrite one
another; branch names matching the 12-character hexadecimal commit-tag format
are reserved.

**Tags are mutable**, including commit tags: a nightly security rebuild of the
same commit replaces its commit tag. To pin the exact image, use the digest
shown in the workflow run summary (`namespace/accord-api@sha256:...`).

These are **development-demo images**, not production releases: the API still
requires Development mode and uses local persona impersonation. The web image
proxies `/api` to the loopback-only API, so it must share the API container's
network namespace. For the existing demo host and origin checks, expose the
web server's container port 8080 as `127.0.0.1:5187` on the API container and
browse to `http://127.0.0.1:5187`. The worker requires its own inventory, SMTP,
and scheduled-outage settings; keep credentials outside the images. Mount a
private writable directory at `/var/lib/accord/public-status` if worker
artifacts need to persist.

The dependency map uses a committed Cytoscape/Dagre browser bundle, so normal
.NET builds do not need npm. To update that bundle, run `npm ci` and then
`npm run build:graph` in `src/Accord.Web`; commit the generated bundle and
license notices with the source and lockfile. The licenses are available in
`src/Accord.Web/wwwroot/graph-licenses.txt`.

The authenticated `api/v1/nodes` endpoints return sanitized reference stubs
or authorized details, create and edit nodes, retire nodes, change visibility,
manage group grants, dependency relationships, and manual status sources.
Inventory supports node-kind profiles, sanitized vendor selection, and
administrator-managed custom taxonomy tags. Label overrides and custom fields
can be displayed, but their administration and custom-field editing are not
yet implemented. Built-in COBIT/CAUDIT content is not bundled.
The dependency-map endpoint returns at most 500 visible nodes and 2,000 visible
relationships and explicitly marks partial results. Edges require both
endpoints to be visible and at least one to be readable; network metadata
requires Read access to both endpoints. The interactive diagram is limited to
150 displayed nodes and 400 displayed relationships; larger views use the
tables until filters narrow the selection.
`api/v1/groups/{groupId}/members` provides SystemAdmin membership management.
Public anonymous publication is separate work in task 7. See
[inventory database operations](docs/inventory-database-operations.md) for
testing and authorization limitations.

Task 5 adds production-inventory outage and planned-maintenance workflows at
`/outages`, including severity/frequency, impact snapshots, timeline updates,
maintenance conflict preview, impact correction, resolution, and owner health
checks at `/outages/health-checks`. Incident and health-check changes persist
notification intent transactionally; the task 6 delivery worker is implemented
in `Accord.Worker`. It sends consolidated outage and
health-check emails, applies per-node preferences and per-outage mutes, retries
durable dispatch records, and automatically starts/ends planned outages. To run
it, configure `ConnectionStrings__Inventory`,
`ScheduledOutages__WorkerActorUserId` with an active inventory service user, and
`Smtp__Host`, `Smtp__Port`, `Smtp__FromAddress`, and `Smtp__EnableSsl`.
`Smtp__UserName` and `Smtp__Password` are optional but must be supplied
together. Keep credentials in a secret store; TLS is required except for a
credential-free loopback development sink such as Mailpit. The current
severity/frequency-to-status matrix remains provisional and requires
product-owner confirmation.

## Safety and scope

This is **not real authentication**. Anyone who can access the local machine
can assume any persona. The host refuses to run outside `Development`, listens
only on IPv4 loopback, checks the host and POST origin, and uses a same-site
HTTP-only cookie. Do not expose it through a proxy or use real or sensitive
data. HTTP is used only for the loopback demo.

The demo graph and incident workflow do not implement the full inventory
and outage requirements. The script creates separate demo tables; it is not the
production schema, and the API never creates or migrates tables at runtime.
Entra ID, production deployment, and the remaining requirements in `docs` are
not implemented. Inventory authorization currently relies on demo identity.
Production authentication and server-side authorization must be implemented
before this application can be deployed or used with institutional data.
