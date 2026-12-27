# Inventory database operations

The inventory foundation is a separate EF Core model and schema, not yet
connected to the demo API or UI. Its initial migration is additive and can be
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

The tests cover inventory relationships, restricted-by-default nodes,
constraints, hard-delete rejection and foreign-key restrictions, filtered
soft-deleted identities, and PostgreSQL optimistic concurrency. They do not
implement or verify the later authorization and inventory UI workflows.
