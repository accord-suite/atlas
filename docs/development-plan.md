# Accord development plan

## Progress checklist

- [x] [1. Inventory foundation](#1-inventory-foundation)
- [ ] [2. Federated authorization and visibility](#2-federated-authorization-and-visibility)
- [ ] [3. Inventory workflows and taxonomy](#3-inventory-workflows-and-taxonomy)
- [ ] [4. Dependency graph and status engine](#4-dependency-graph-and-status-engine)
- [ ] [5. Incident and maintenance workflows](#5-incident-and-maintenance-workflows)
- [ ] [6. Durable notifications and background worker](#6-durable-notifications-and-background-worker)
- [ ] [7. Public status and out-of-band publication](#7-public-status-and-out-of-band-publication)
- [ ] [8. Operational views and usability](#8-operational-views-and-usability)
- [ ] [9. Production identity and integration boundary](#9-production-identity-and-integration-boundary)
  - [ ] Implement real Microsoft Entra ID authentication for the web app and API.
- [ ] [10. Release hardening and deployment](#10-release-hardening-and-deployment)

Mark a step complete when its exit criteria are met.

This is the proposed development order from the current demo to an initial
deployable release. The requirements do not define a formal Phase 1 feature
list, so the sequence and release scope below are a planning proposal, not an
approved reclassification of their priorities.

The [FURPS+ requirements](./functional-requirements-document-furps-accord.md),
[data model](./data-model-design-document-accord.md),
[interface requirements](./interface-requirements-document-ui-accord.md), and
[security design](./security-governance-design-document-accord.md) remain the
sources for detailed behavior. Resolve ambiguities with stakeholders before
declaring a requirement complete.

## Starting point and constraints

The current .NET 10 Blazor WebAssembly demo has local personas, a PostgreSQL
demo graph, basic restricted access, status propagation, incidents and
updates, polling, health checks, and smoke tests. These are partial
implementations, not the production data model or full authorization system.

The demo is complete; its impersonation remains available only for local
development. It is not authentication: the demo remains development-only,
loopback-only, and limited to fictional data. Implementing Entra ID is a tracked
task and a release prerequisite, not an optional production alternative.

Follow the [coding standards](./coding-standards-accord.md): controllers
validate transport input, call `Accord.Api.Core` services, and map results;
Razor components and code-behind call injected services in
`Accord.Web.Core/Services` rather than making HTTP requests directly.

## Development order

### 1. Inventory foundation

Create `Accord.Domain` with the required node, layer, environment, lifecycle,
criticality, visibility, and health types. Introduce the production-oriented
node schema, PostgreSQL mappings and migrations, UUIDv7 IDs, concurrency and
soft-delete rules, and DBA-run deployment scripts without runtime DDL.

Model organizations, people, groups, owners, and node grants sufficiently to
support authorization and inventory. The foundation schema is additive and
leaves fictional demo data in its existing tables; decide separately whether
to import that data before replacing or removing the demo tables. See
[inventory database operations](./inventory-database-operations.md).

**Exit:** A fresh database and an upgrade from the supported previous schema
work; constraints, data preservation, and rollback or recovery procedures are
tested against PostgreSQL.

### 2. Federated authorization and visibility

Implement group membership, organization-scoped creation, cumulative
Reference/Read/Write/Owner grants, privileged roles, and Restricted/Internal/
Public visibility. Default to Restricted. Ensure Reference responses expose
only the permitted sanitized fields and enforce authorization on the server
for every read and mutation.

Use the development persona mechanism to exercise multiple groups and roles
without treating it as real identity. Design the user and group mapping so it
can later be connected to Entra and institutional provisioning.

**Depends on:** 1. **Exit:** PostgreSQL and API tests cover overlapping
grants, revoked access, role boundaries, unauthorized mutations, and sanitized
projections.

### 3. Inventory workflows and taxonomy

Implement create, edit, detail, and retirement workflows with owner/contact,
environment, lifecycle, criticality, and visibility fields. Add the node-kind
profiles, vendor data, quick registration, COBIT/CAUDIT tags, and built-in
taxonomy presets described in the data model. Provide UI validation and retain
authoritative validation in services.

**Depends on:** 1-2. **Exit:** An authorized user can register, find, edit,
and retire an inventory record; unauthorized users cannot access or change
restricted details.

### 4. Dependency graph and status engine

Replace the demo graph with the production node and edge model. Support
provider-to-consumer relationships, Hard/Soft and HostedOn semantics,
approval and relevant relationship metadata, layer validation, and safe
concurrent cycle prevention. Implement direct and effective status, history,
and cycle-safe blast-radius queries, preserving overlapping-impact behavior.

**Depends on:** 1-3. **Exit:** PostgreSQL tests cover DAG integrity,
concurrent writes, hard/soft propagation, overlapping incidents, and access
sanitization; query performance is measured against the documented target.

### 5. Incident and maintenance workflows

Build the outage lifecycle on the production graph: planned and unplanned
outages, severity/frequency selection, affected nodes, updates, resolution,
impact snapshots, and maintenance conflict preview. Add owner health-check
requests and responses, including the missed-affected-system workflow.

**Depends on:** 2-4. **Exit:** An incident administrator can record, update,
and resolve an outage; the correct impact and history survive restart and
remain visible only to authorized users.

### 6. Durable notifications and background worker

Add the worker and transactional control records. Persist a dispatch record
with each relevant domain change; claim work safely across workers, deduplicate,
retry with backoff, recover stuck jobs, and record outcomes. Send consolidated
outage notifications to affected owners, respecting subscriptions and mutes.

**Depends on:** 3-5. **Exit:** Integration tests demonstrate atomic enqueue,
concurrent claiming, retries, deduplication, and recovery after worker restart.

### 7. Public status and out-of-band publication

Create a mobile-friendly, unauthenticated static status page and publish it
through the durable worker. Export only sanitized Public + Prod services and
keep the last successfully published artifact available during campus or API
outages. Verify the page and publication meet the documented accessibility,
latency, and resilience targets.

**Depends on:** 2, 4-6. **Exit:** Tests prove restricted, internal, and
non-production data cannot enter public artifacts and that publication
recovers from transient failures.

### 8. Operational views and usability

Complete service-desk triage with root causes, ownership, contacts, aliases,
ticket routing, and knowledgebase links. Add the personalized dashboard,
application catalogue, integrations view, outage calendar, and maintenance
banners. Implement the layered flow and graph views, impact/contact popup,
email hand-off, and relevant exports. Introduce thin Fluent UI wrappers and
verify WCAG 2.1 AA, including non-color status indicators.

**Depends on:** 3-5; public-page accessibility also depends on 7. **Exit:**
Representative personas can complete the documented workflows; accessibility,
polling, tab-focus refresh, and browser error states are tested.

### 9. Production identity and integration boundary

Implement real Microsoft Entra ID authentication: configure the Blazor
WebAssembly app to sign in and acquire API tokens using OIDC/MSAL, and
configure the API to validate tokens and enforce privileged roles. Handle
sign-out, expired sessions, and denied access. Connect identity and group
provisioning to the authorization model; remove or strictly isolate
impersonation from deployed environments. Implement the versioned integration
API, machine role, API-managed mode, and provisioning interfaces as required
for adoption.

**Depends on:** 2-3. This work can proceed alongside 4-8 once the authorization
contracts are stable, but must be complete before deployment or institutional
data use. **Exit:** Real identities and machine clients are tested for
authentication, authorization, denial, and provisioning; impersonation cannot
be enabled in production.

### 10. Release hardening and deployment

Complete audit logging, data hygiene, configurable labels and custom fields;
add CI builds, unit tests, PostgreSQL integration tests, browser tests, and
dependency checks. Provide the documented container deployment, health and
readiness checks, configuration and secrets handling, observability, backup,
restore, and operator documentation.

**Depends on:** 1-9 for the proposed initial release. **Exit:** Run an
end-to-end release exercise with production authentication, least-privilege
database access, failure/recovery tests, security review, accessibility checks,
and measurements against the applicable reliability and performance targets.
No release or use of institutional data is permitted with demo impersonation.

## Subsequent and scope-dependent work

Prioritize remaining documented should-have/could-have capabilities with
stakeholders, including governance dashboards and attestations, bulk import,
connectors, optional Teams sync, and additional exports. Their placement is a
scope decision, not an assertion that all are Phase 2.

The requirements explicitly identify the vendor vetting survey and inbound
webhooks as Phase 2/deferred. Do not include them in the initial release
without an explicit scope change.

## Working agreement

Deliver each step in small vertical slices with focused tests and directly
related documentation. Preserve working demo behavior while transitioning,
and record any deliberate contract or data-migration changes. Update this plan
as scope decisions are made; completing a step does not by itself establish
compliance with every associated requirement.
