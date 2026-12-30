# Database operations

Accord uses the inventory EF Core migrations and PostgreSQL 16 or later. The
pre-release development migration history was replaced with a single
`InitialAccord` baseline. Databases created using the previous migration chain
are incompatible: preserve or back up any data you need and use a new empty
database. The application does not delete or automatically replace an existing
schema.

## Fresh installation

The standalone Compose stack runs a one-shot initializer. Under a PostgreSQL
advisory lock, it applies EF migrations and creates an initial org unit
and impersonation identities in a single transaction, but only if the schema
is empty. It creates no sample services, incidents, or dependencies. Set
`ACCORD_ORG_UNIT_NAME` before the first run to change the default
org unit name. Subsequent runs leave existing schemas untouched.

For manual deployment, an authorized DBA can apply the idempotent
`db-init/accord-baseline.sql` to an empty database. That SQL creates the schema
and built-in component options, not the initial org unit or impersonation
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

The hosting migration preserves existing nodes and dependencies. It seeds
default hosting type pairs by matching the built-in component type names. If a
built-in type was renamed, its pairs are not guessed; review and add the
appropriate defaults under Administration > Inventory > Default hosting types.
The defaults identify Network hosting Server; Server hosting IIS, Apache, SFTP
Server, Database, File Share, Background System and ETL - Automated; IIS and
Apache hosting Web Application and Web API; and SaaS Cloud Host hosting Server,
Web Application, Web API, Database and File Share.

Matching imported dependencies are created as approved hosting relationships;
nonmatching dependencies remain ordinary dependencies. Selecting endpoints in
the editor suggests hosting for matching types, but any component type may
host another and the user may override the suggestion. Users need Write access
to the hosted component and Read access to the host; manually proposed hosting
requires approval. Hosting propagates the full upstream status regardless of
dependency strength. The map uses the deepest visible approved host as the
boundary, breaking ties deterministically; additional hosts remain links.

Existing relationships are not changed automatically. An administrator may
review and explicitly select matching approved hard dependencies under Default
hosting types, then apply the defaults. This retains approval and equivalent
full status propagation, leaves unselected relationships untouched, and
rejects stale selections. Soft and unapproved dependencies require individual
editing and approval. Changing or removing a default does not invalidate
existing hosting relationships.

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
