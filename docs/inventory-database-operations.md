# Inventory database operations

The inventory foundation is a separate EF Core model and schema, used by the
inventory API and inventory UI but not the demo dashboard. Its initial
migration is additive and can be applied to an empty database or an existing
version-5 demo database. It neither
alters nor imports `demo_*` data. A later inventory transition must explicitly
decide how, or whether, to migrate fictional demo records.

## Deployment

The checked-in inventory scripts `006-inventory.sql`, `007-inventory-audit.sql`,
`008-inventory-profiles.sql`, `009-inventory-taxonomy.sql`,
`010-inventory-display-contracts.sql`, `011-vendor-concurrency.sql`, and
`012-inventory-graph-status.sql`, `013-inventory-dependency-concurrency.sql`,
`014-inventory-incidents.sql`, `015-durable-notifications-worker.sql`,
`016-public-status-publication.sql`, `017-technology-sublayer.sql`, and
`018-unique-inventory-node-names.sql`, and
`019-unify-dependency-relationships.sql`, and `020-component-catalog.sql` are
generated from EF Core migrations and can be applied repeatedly in that order.
They track application in `__EFMigrationsHistory`; do not manually alter migration history. Run them
with a DBA account authorized to create the required tables, indexes, and
constraints. The runtime account must not run schema changes.

1. Stop or coordinate writes and take a verified backup before an upgrade.
2. Check for existing conflicting inventory tables or migration history;
   this initial migration assumes the inventory tables do not already exist.
3. Run each inventory script in order with `psql -v ON_ERROR_STOP=1 -f
   db-init\<script>` against the intended database using the institution's
   approved connection and credential handling. For an existing inventory
   database, apply the missing scripts after `006`; take a backup first.
4. Confirm the migration history and application readiness before allowing
   writes. The readiness endpoint checks the demo schema and the inventory
   migration history; it does not verify every inventory table or record.

   Before applying `018`, resolve duplicate names among all non-deleted nodes,
   including retired records. Name comparison uses PostgreSQL `lower(btrim(name))`
   across all kinds. The index creation fails transactionally if duplicates remain;
   it never renames or deletes records. With writes stopped, a DBA can find
   conflicts using:

   ```sql
   SELECT lower(btrim(name)) AS normalized_name, count(*), array_agg(id)
   FROM nodes WHERE deleted_at IS NULL
   GROUP BY lower(btrim(name)) HAVING count(*) > 1;
   ```

   Resolve each conflict through an authorized process, then apply `018` before
   deploying the import-enabled application. The unique index also protects
   against concurrent writers that do not use the application mutation lock.

   Before applying `019`, check for active Hosted on and Depends on edges with
   the same provider and consumer. Reconcile such pairs through an authorized
   process, preserving their approval, direction, notes and network details as
   appropriate; the migration fails rather than choosing between them:

   ```sql
   SELECT hosted.id AS hosted_id, dependency.id AS dependency_id
   FROM dependency_edges hosted
   JOIN dependency_edges dependency
     ON dependency.source_node_id = hosted.source_node_id
    AND dependency.target_node_id = hosted.target_node_id
    AND dependency.ended_at IS NULL AND dependency.relationship_type = 1
   WHERE hosted.ended_at IS NULL AND hosted.relationship_type = 2;
   ```

   The migration converts remaining active Hosted on edges to Hard Depends on
   edges, preserving their previous full-propagation behavior and approval
   state. Historical ended edges remain unchanged. This conversion cannot be
   reversed automatically; retain a verified backup.

   Script `020` seeds the component value lists and maps the four existing
   lifecycle behaviors to Pre-Release, Mature, Deprecated and End of Life.
   Existing application profiles marked centrally managed map to Managed;
   those not marked centrally managed map to Unknown, since the old boolean
   cannot distinguish Unmanaged from unknown. Recognized legacy technical-fit
   values are mapped; other legacy values remain in the application profile.
   Review these mappings before deployment. Criticality is not changed.

The schema creation statements run transactionally. If an upgrade fails,
investigate the error and correct the cause before retrying; the migration
history table may exist even when the migration itself was rolled back.

### Development-only update page

The loopback-only demo checks the inventory EF migration history, and the demo
EF history when present, before serving normal API operations. If an update is needed, the browser shows an
update screen and the worker pauses. A user can select the demo SystemAdmin
persona, attest that a backup was performed, and run pending migrations from
that screen. The checkbox records an attestation; it does not create or verify
a backup. The update feature is disabled unless both of these settings are
provided to the API:

```text
DatabaseUpdates__Enabled=true
ConnectionStrings__InventoryMigration=<privileged PostgreSQL connection string>
```

Keep the migration credential in an approved secret store, not source control.
It must connect to the same database, server and effective search path as
`ConnectionStrings__Inventory`. Prefer a separately privileged migration role;
the normal API and worker accounts should not have DDL privileges but must
be able to read `__EFMigrationsHistory` and, when present,
`__EFDemoMigrationsHistory`. The demo host does not start migrations
automatically. The standalone Compose initialization job applies both sets of
migrations only to an empty schema. Legacy databases created with the demo SQL
scripts have no demo EF history and continue to use their existing demo-schema
upgrade procedure; the update page does not automatically baseline them.
The maintenance lock requires
direct PostgreSQL connections or session-mode pooling; transaction-mode
connection proxies do not preserve the required session locks.

**Demo personas are not authentication.** Anyone with local access can select
SystemAdmin and trigger the update while it is enabled. Enable it only in an
isolated development environment containing fictional data; disable it after
the update. It is not a production feature or a replacement for real identity
and authorization.

Before upgrading, take and verify a backup and perform the `018` and `019`
preflight checks above. Stop older Accord instances and any external database
writers: only the updated API and worker participate in the maintenance lock.
The update waits for no active operations; if they are still running, it
reports that the database is busy and can be retried. EF can commit earlier
migrations before a later one fails, so a failed update can leave some
migrations applied. Review the server logs and database state before retrying
or restoring the backup. Incompatible or newer migration histories are blocked
and require operator intervention.

To regenerate the idempotent script after an EF migration, restore the pinned
tool and run from the repository root:

```powershell
dotnet tool restore
dotnet ef migrations script 0 InitialInventory --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\006-inventory.sql
dotnet ef migrations script InitialInventory InventoryAudit --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\007-inventory-audit.sql
dotnet ef migrations script InventoryAudit InventoryProfiles --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\008-inventory-profiles.sql
dotnet ef migrations script InventoryProfiles InventoryTaxonomy --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\009-inventory-taxonomy.sql
dotnet ef migrations script InventoryTaxonomy InventoryDisplayContracts --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\010-inventory-display-contracts.sql
dotnet ef migrations script InventoryDisplayContracts VendorConcurrency --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\011-vendor-concurrency.sql
dotnet ef migrations script VendorConcurrency InventoryGraphAndStatus --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\012-inventory-graph-status.sql
dotnet ef migrations script InventoryGraphAndStatus InventoryDependencyConcurrency --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\013-inventory-dependency-concurrency.sql
dotnet ef migrations script InventoryDependencyConcurrency InventoryIncidents --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\014-inventory-incidents.sql
dotnet ef migrations script InventoryIncidents DurableNotificationsAndWorker --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\015-durable-notifications-worker.sql
dotnet ef migrations script DurableNotificationsAndWorker PublicStatusPublication --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\016-public-status-publication.sql
dotnet ef migrations script PublicStatusPublication TechnologySublayer --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\017-technology-sublayer.sql
dotnet ef migrations script TechnologySublayer UniqueInventoryNodeNames --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\018-unique-inventory-node-names.sql
dotnet ef migrations script UniqueInventoryNodeNames UnifyDependencyRelationships --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\019-unify-dependency-relationships.sql
dotnet ef migrations script UnifyDependencyRelationships ComponentCatalog --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\020-component-catalog.sql
```

Review the generated SQL and test both fresh installation and upgrades before
deployment. The design-time context does not connect to a database when
generating migrations or scripts.

## Backup and recovery

Before upgrading, use `pg_dump -Fc` to produce a protected backup and verify it
by restoring into a separate empty database with `pg_restore --exit-on-error`.
If recovery is required, stop writes, restore the pre-upgrade backup into a new
database, verify inventory and any existing demo data, and switch clients only
after the designated operator approves. Do not restore over or delete the
existing database as an automatic recovery step. Coordinate credentials,
retention, and cutover with the database administrator.

## PostgreSQL integration tests

Create a dedicated disposable PostgreSQL 16+ test database, apply inventory
scripts `006` through `020`, and set `ConnectionStrings__InventoryTest` to that
database. The tests create synthetic records and do not clean them up; never
target a shared or production database.

```powershell
dotnet test tests\Accord.Inventory.Tests\Accord.Inventory.Tests.csproj
```

The tests cover inventory persistence and server-side authorization, including
overlapping grants, revocation, roles, visibility, scoped creation, row-versioned
dependency edits and reapproval, hard/soft propagation, graph approval
and cycles, overlapping status sources and history, and retirement guards.
Incident workflow tests cover severity/frequency status changes, outage update
and resolution history, impact snapshots, overlapping outage corrections,
maintenance conflict scoping, owner health-check authorization, and transactionally
persisted dispatch intent. Worker tests cover concurrent `SKIP LOCKED` claims,
retry backoff, dead-lettering, five-minute lease recovery, deduplicated email
logs, subscription/mute filtering, health-check notification, atomic rollback,
scheduled outage transitions with an explicit audit actor, and the P-04
sub-60-second target under a single-worker local PostgreSQL test. The worker
requires `ConnectionStrings__Inventory`, valid `DispatchWorker` settings,
`ScheduledOutages__WorkerActorUserId` referencing an active inventory user,
and valid SMTP settings. Keep SMTP credentials in the deployment secret store;
TLS is required except for credential-free loopback Mailpit in development.

The SMTP adapter can be tested without sending real email by starting local
Mailpit and setting `MAILPIT_SMTP_HOST=127.0.0.1` and
`MAILPIT_SMTP_PORT=1025`, then running:

```bash
dotnet test tests/Accord.Inventory.Tests/Accord.Inventory.Tests.csproj \
  --filter FullyQualifiedName~MailpitSmtpIntegrationTests
```

The outage severity/frequency policy matrix remains an open product gate;
task 6 does not change that provisional mapping.
The graph/status migrations were exercised both on a fresh database and
as an upgrade preserving fixture data. Its recursive status query was measured
on PostgreSQL 16.13 with 10,000 synthetic nodes, 90,000 approved edges in a
10-layer DAG, and one active outage source; three query-only `EXPLAIN ANALYZE`
runs took 14.6–19.7 ms. This is a synthetic query benchmark, not production
capacity evidence. For HTTP tests, initialize a separate disposable database
with scripts `001`–`020`
and apply `tests\fixtures\inventory-personas.sql` once. Set both
`ConnectionStrings__Demo` and `ConnectionStrings__Inventory` for the
development API, start it, and run `tests\inventory-api-smoke.ps1`. The API
smoke test modifies fixture records and requires a fresh fixture for each run.
For browser tests, also apply `tests\fixtures\inventory-display.sql` once,
then run `node tests\inventory-ui-smoke.cjs` against the running development
API. It exercises inventory workflows and includes automated accessibility
checks, narrow-screen keyboard scrolling, and a reference-only view; these
checks do not replace manual WCAG verification.

## Authorization boundary

The development API resolves a cookie subject to an active inventory user;
group memberships and grants are read from the database, not the cookie.
SystemAdmin has Owner access; IncidentAdmin, ServiceDesk, and GovernanceAdmin
have at least Read. Internal and Public nodes grant mapped authenticated users
at least Read; Restricted nodes require a grant or privileged role. Anonymous
Public access is limited to the future sanitized publication workflow, not
the inventory API. Reference responses contain only `id`, `name`, `nodeKind`,
and current `effectiveStatus`.

Non-admin creation requires membership in a `can_create_nodes` group in the
target active organization. It is limited to technology and
application/process nodes and gives that group Owner; SystemAdmin may also
create business-layer nodes. The current membership endpoints are restricted
to SystemAdmin. Authorization-sensitive API writes use a shared PostgreSQL
transaction advisory lock; future provisioning, soft-deletion, and other
writers that change these permissions must coordinate with the same lock.
Direct database writes that bypass it are not protected from races.

The fixture and cookie personas are fictional development aids, not real
authentication or provisioning. The API cannot be deployed or used with real
data until production identity and authorization are integrated.

Inventory changes record the active actor, target, action, and timestamp in
the same transaction. The audit records do not yet contain field-level
before/after values. No official COBIT/CAUDIT values are bundled. The optional
browser fixture provides fictional preset and tag examples only; administrators
can create fictional or appropriately licensed custom presets and framework tags.
Label and custom-field
administration, custom-field editing, and full accessibility verification
remain open.
