# Database operations

Accord uses the inventory EF Core migrations and PostgreSQL 16 or later. The
pre-release development migration history was replaced with a single
`InitialAccord` baseline. Databases created using the previous migration chain
are incompatible: preserve or back up any data you need and use a new empty
database. The application does not delete or automatically replace an existing
schema.

## Fresh installation

The standalone Compose stack runs a one-shot initializer. Under a PostgreSQL
advisory lock, it applies EF migrations and creates an initial organization
and impersonation identities in a single transaction, but only if the schema
is empty. It creates no sample services, incidents, or dependencies. Set
`ACCORD_ORGANIZATION_NAME` before the first run to change the default
organization name. Subsequent runs leave existing schemas untouched.

For manual deployment, an authorized DBA can apply the idempotent
`db-init/accord-baseline.sql` to an empty database. That SQL creates the schema
and built-in component options, not the initial organization or impersonation
identities; provision those separately if not using the initializer.

## Updates and recovery

Back up the database and verify the backup by restoring it to a separate empty
database before upgrading. An explicitly enabled local SystemAdmin update page
can apply pending EF migrations after backup confirmation. The checkbox records
an attestation; it does not create or verify a backup.

Set `DatabaseUpdates__Enabled=true` and `ConnectionStrings__InventoryMigration`
to a privileged connection to the same database, server and effective search
path as `ConnectionStrings__Inventory`. Keep credentials in an approved secret
store. Older Accord instances and external writers must be stopped before an
update. The maintenance lock requires direct PostgreSQL connections or
session-mode pooling. An incompatible migration history is blocked rather than
modified. EF may commit earlier migrations before a later one fails; inspect
the database and logs before retrying or restoring.

**Impersonation is not authentication.** Anyone with local access can select
SystemAdmin. Use this application and update page only in an isolated
environment with fictional data; real identity is a release prerequisite.

To regenerate the idempotent baseline SQL from the repository root:

```sh
dotnet tool restore
dotnet ef migrations script --idempotent --project src/Accord.Infrastructure \
  --startup-project src/Accord.Infrastructure --context InventoryDbContext \
  --output db-init/accord-baseline.sql
```

Review generated SQL before use. To run PostgreSQL integration tests, apply the
baseline SQL to a dedicated disposable database and set
`ConnectionStrings__InventoryTest`. Tests create synthetic records and do not
clean them up; never target a shared or production database.
