# Accord

Accord is a .NET 10 Blazor WebAssembly and ASP.NET Core application for inventory,
dependencies, incidents and service status. Development is ongoing; see the
[development plan](docs/development-plan.md).

**Impersonation is not authentication.** Until real identity is implemented,
run only in an isolated environment with fictional data.

See the [development plan](docs/development-plan.md) for the proposed order
of remaining work and release prerequisites.

## Run with Docker Compose

With Docker Compose installed, download the [example stack](compose.example.yml)
and run it from its directory. No repository checkout or local .NET SDK is required:

```bash
docker compose -f compose.example.yml up -d
```

Open [Accord](http://127.0.0.1:5187) and [Mailpit](http://127.0.0.1:8025).
The stack uses `thestamp/accord-api`, `thestamp/accord-web`, and
`thestamp/accord-worker` with the `latest-feature-initial` tag, plus PostgreSQL and
Mailpit. Those application images must first have been published to Docker Hub.
On the first start, an initialization container applies the inventory EF
baseline to an empty database. It creates an org unit named `Default org unit`
and five impersonation identities, but no example services or incidents. Set
`ACCORD_ORG_UNIT_NAME` before the first start to choose another name.
Mailpit captures mail rather than delivering it externally.

Sign in as the SystemAdmin persona and select **Inventory → Org units and
groups** to manage org units, groups, users, identity mappings, and memberships.
External group keys and user subject IDs are mappings only; synchronization
and authentication are not enabled by editing them.
Moving a group retains its memberships and component grants; deletion is blocked
while references remain.
Choosing an owning group gives it owner access; an owner can manage individual
group access levels on the component page.

Under **Inventory administration → Manage custom fields and edit taxonomy**,
administrators can configure typed fields and edit preset and option labels.
Component writers can update applicable values under Governance. Field kind,
key and type, and taxonomy codes remain fixed to preserve existing data.
Required custom fields are enforced when saving custom fields, not when
registering or importing components.

**Use fictional data only.** This example has a publicly known database
password, persona impersonation, and a privileged migration
connection. It is not production-ready. Database and public-status data use
named volumes. Automatic initialization only runs when the database schema is
empty; existing databases are never automatically migrated or reseeded.
Back up existing data and follow the
[upgrade instructions](docs/inventory-database-operations.md) when updating
images. If initialization fails, inspect
`docker compose -f compose.example.yml logs initialize db`. Restore a verified
backup, or recreate the database volume only after confirming its contents are
disposable. The database health check indicates PostgreSQL availability;
check `/health/ready` for application schema readiness.

## Run from source

Install the .NET 10 SDK and PostgreSQL 16 or later. Set
`ConnectionStrings__Inventory` to an empty dedicated database, set
`DatabaseBootstrap__Run=true` and run the API once to apply migrations and
create the org unit and impersonation identities. Optionally set
`DatabaseBootstrap__OrgUnitName`. Then unset `DatabaseBootstrap__Run`
and start the API normally. Alternatively, a DBA can apply
`db-init/accord-baseline.sql`; identity mappings and an org unit must then
be provisioned separately.

Open [http://127.0.0.1:5187](http://127.0.0.1:5187), select a persona, and
use the inventory and operational views. Local `/health/live` and
`/health/ready` endpoints report process and schema readiness.

The migration history was reset before release. Earlier development databases
are incompatible with this baseline; back up anything important and use a new
empty database. No existing database is automatically overwritten.

The worker writes the generated public-status HTML to the private
`src/Accord.Api/App_Data/PublicStatus` folder by default. The app review page
renders the sanitized status data through an authenticated JSON endpoint; the
HTML artifact is not served from the web root. External static-site publishing
is a deferred follow-up. A separately deployed worker must set
`PublicStatus__OutputDirectory` to an absolute writable private folder.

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
migrations against an empty disposable schema.
Use `--personas` to exercise incident handoff, triage, inventory, governance
reviews and graph navigation through five independent Chromium sessions
signed in using the persona picker. See [recommendations](recommendations.md)
for the task findings and [the tracker](improvement-tracker.md) for progress.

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

These are **development images**, not production releases: the API still
requires Development mode and uses local persona impersonation. The web image
proxies `/api` to the loopback-only API, so it must share the API container's
network namespace. For the existing host and origin checks, expose the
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

For demo delivery, run the **worker** alongside the API and Mailpit (the
example Compose file wires these together). In **Groups and users → Users**,
set a fictional email and enable **Federated partner outage alerts**. The
seeded partner uses `partner@example.test`. Grant a group containing that user
Read or higher on an affected component. The worker sends one email per
recipient per incident event, including each timeline update and downstream
impact. Explicit node opt-outs and outage mutes still apply. A Reference grant
alone does not subscribe a partner. Check `http://127.0.0.1:8025` for messages;
an API success means queued, not SMTP acceptance.

With the local `postgres:16` and `axllent/mailpit:latest` images and the
browser test dependencies, run `sh tests/run-inventory-container-smoke.sh --mailpit`
on Linux to exercise the API and worker and inspect the captured emails in
an isolated Mailpit instance. It does not send mail to your configured server.

## Safety and scope

This is **not real authentication**. Anyone who can access the local machine
can assume any persona. The host refuses to run outside `Development`, listens
only on IPv4 loopback, checks the host and POST origin, and uses a same-site
HTTP-only cookie. Do not expose it through a proxy or use real or sensitive
data. HTTP is used only for the loopback development host.

Entra ID, production deployment, and the remaining requirements in `docs` are
not implemented. Inventory authorization currently relies on impersonation.
Production authentication and server-side authorization must be implemented
before this application can be deployed or used with institutional data.
