# Inventory database operations

The inventory foundation is a separate EF Core model and schema, used by the
inventory API but not the demo UI. Its initial migration is additive and can be
applied to an empty database or an existing version-5 demo database. It neither
alters nor imports `demo_*` data. A later inventory transition must explicitly
decide how, or whether, to migrate fictional demo records.

## Deployment

The checked-in [inventory script](../db-init/006-inventory.sql) is generated
from the EF Core migration and can be applied repeatedly. It tracks application
in `__EFMigrationsHistory`; do not manually alter migration history. Run it
with a DBA account authorized to create the required tables, indexes, and
constraints. The runtime account must not run schema changes.

1. Stop or coordinate writes and take a verified backup before an upgrade.
2. Check for existing conflicting inventory tables or migration history;
   this initial migration assumes the inventory tables do not already exist.
3. Run `psql -v ON_ERROR_STOP=1 -f db-init\006-inventory.sql` against the
   intended database using the institution's approved connection and
   credential handling.
4. Confirm the migration history and application readiness before allowing
   writes. The demo readiness endpoint checks only the demo schema and does
   not validate this separate inventory schema.

The schema creation statements run transactionally. If an upgrade fails,
investigate the error and correct the cause before retrying; the migration
history table may exist even when the migration itself was rolled back.

To regenerate the idempotent script after an EF migration, restore the pinned
tool and run from the repository root:

```powershell
dotnet tool restore
dotnet ef migrations script --idempotent --project src\Accord.Infrastructure --startup-project src\Accord.Infrastructure --context InventoryDbContext --output db-init\006-inventory.sql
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

Create a dedicated disposable PostgreSQL 16+ test database, apply
`db-init\006-inventory.sql`, and set `ConnectionStrings__InventoryTest` to
that database. The tests create synthetic records and do not clean them up;
never target a shared or production database.

```powershell
dotnet test tests\Accord.Inventory.Tests\Accord.Inventory.Tests.csproj
```

The tests cover inventory persistence and server-side authorization, including
overlapping grants, revocation, roles, visibility, and scoped creation. For
HTTP tests, initialize a separate disposable database with scripts `001`–`006`
and apply `tests\fixtures\inventory-personas.sql` once. Set both
`ConnectionStrings__Demo` and `ConnectionStrings__Inventory` for the
development API, start it, and run `tests\inventory-api-smoke.ps1`. The API
smoke test modifies fixture records and requires a fresh fixture for each run.

## Authorization boundary

The development API resolves a cookie subject to an active inventory user;
group memberships and grants are read from the database, not the cookie.
SystemAdmin has Owner access; IncidentAdmin, ServiceDesk, and GovernanceAdmin
have at least Read. Internal and Public nodes grant mapped authenticated users
at least Read; Restricted nodes require a grant or privileged role. Anonymous
Public access is limited to the future sanitized publication workflow, not
the inventory API. Reference responses contain only `id`, `name`, `nodeKind`,
and `effectiveStatus`; the latter is `null` until task 4 supplies status.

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
