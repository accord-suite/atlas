# Accord development plan

## Progress checklist

- [x] [1. Inventory foundation](#1-inventory-foundation)
- [x] [2. Federated authorization and visibility](#2-federated-authorization-and-visibility)
- [x] [3. Inventory workflows and taxonomy](#3-inventory-workflows-and-taxonomy)
  - [x] Establish inventory UI accessibility baseline and shared components.
  - [x] Deliver basic inventory registration, details, editing, and retirement.
  - [x] Add profiles, vendors, taxonomy presets, and tags.
    - [x] Implement node-kind profiles, vendor management, and custom framework tags.
    - [x] Provide fictional taxonomy examples for disposable testing.
  - [x] Verify authorized workflows and deployment upgrades.
- [ ] [4. Dependency graph and status engine](#4-dependency-graph-and-status-engine)
  - [ ] Define graph, approval, status-source, and retirement rules.
  - [ ] Persist and authorize dependency relationships; prevent concurrent cycles.
  - [ ] Implement direct/effective status, history, and blast-radius computation.
  - [ ] Connect inventory status, dependency selection, and graph-aware retirement.
  - [ ] Verify concurrency, authorization, migrations, and performance.
- [ ] [5. Incident and maintenance workflows](#5-incident-and-maintenance-workflows)
- [ ] [6. Durable notifications and background worker](#6-durable-notifications-and-background-worker)
- [ ] [7. Public status and out-of-band publication](#7-public-status-and-out-of-band-publication)
- [ ] [8. Operational views and usability](#8-operational-views-and-usability)
- [ ] [9. Production identity and integration boundary](#9-production-identity-and-integration-boundary)
  - [ ] Implement real Microsoft Entra ID authentication for the web app and API.
- [ ] [10. Release hardening and deployment](#10-release-hardening-and-deployment)

Mark a step complete when its exit criteria are met. Completed steps establish
their stated foundation, not every later feature that builds on it.
Task 3's manual accessibility review is tracked separately under
[Requires manual review](#requires-manual-review) and remains a release gate.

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
demo graph, status propagation, incidents and updates, polling, health checks,
and smoke tests. Tasks 1-2 also provide a separate inventory schema and
authorized inventory API with database-backed groups and grants. Task 3 has an
initial inventory UI, profiles, and custom taxonomy, with automated API,
PostgreSQL, browser, and accessibility smoke checks. Manual accessibility
review remains open. The dashboard still uses demo data, and
inventory `effectiveStatus` is unavailable until task 4. These are foundations,
not a production-ready identity or complete inventory and authorization system.

The demo is complete; its impersonation remains available only for local
development. It is not authentication: the demo remains development-only,
loopback-only, and limited to fictional data. Implementing Entra ID is a tracked
task and a release prerequisite, not an optional production alternative.

Follow the [coding standards](./coding-standards-accord.md): controllers
validate transport input, call `Accord.Api.Core` services, and map results;
Razor components and code-behind call injected services in
`Accord.Web.Core/Services` rather than making HTTP requests directly.

For each new slice, add focused tests, authorization checks, accessible UI
states, required audit records, documentation, and DBA-run migrations as
appropriate; do not defer these basics until release hardening. New
authorization-sensitive mutations and provisioning paths must coordinate with
the existing inventory mutation lock, including soft-deletion and revocation.
Maintain demo regression checks until the corresponding demo path is retired.
Replace `Demo` services and endpoints only as their real counterparts become
usable; keep impersonation explicitly development-only until task 9 replaces
or isolates it.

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
projections. This completed foundation covers the current inventory endpoints;
each later endpoint must apply and test the same rules. Production identity,
provisioning, and anonymous public publication remain in tasks 9 and 7.

### 3. Inventory workflows and taxonomy

Build the first inventory vertical slices against the real inventory API:

1. Establish accessible Fluent UI primitives and thin local wrappers needed by
   inventory forms, dialogs, notifications, and grids. Reuse them in later
   screens; include keyboard, non-color status, loading, empty, and error states.
2. Deliver searchable inventory, detail, create, edit, and retirement workflows,
   including owners/contacts, environment, lifecycle, criticality, and
   visibility. Enforce server-side authorization and validation, handle
   optimistic concurrency conflicts, and preserve restricted-by-default
   creation. Retirement must preserve historical data.
3. Add node-kind profiles and adaptive forms, vendor data with sanitized
   partner selection, quick registration, framework tags, and configurable
   taxonomy presets described in the data model. Use fictional examples for
   development and testing rather than treating examples as official
   COBIT/CAUDIT data. Establish the data and
   rendering contracts for configurable labels and custom fields; task 10
   completes their administrative and operational support.
4. Add migrations and DBA-run scripts, browser and PostgreSQL/API tests, and
   documentation. Exercise the workflows with the development personas.

Quick registration can be delivered before graph selection exists; task 4
adds authorized upstream dependency selection and graph-aware retirement
checks. Task 5 connects the missed-affected-system workflow to it. Do not copy
third-party taxonomy content without confirming its redistribution rights.

**Implemented:** Core inventory workflows, profiles, sanitized vendor selection,
custom presets, framework tagging, label overrides, and read-only custom-field
display are implemented. Optional test fixtures provide fictional preset and
framework-tag examples, not official COBIT or CAUDIT data. Presets are selected
from a dropdown; active framework tags are currently selected using checkboxes.
Production defaults are outside task 3 and are tracked in the analysis list.
Custom-field editing and administration belong to task 10. Manual accessibility
verification is tracked as a separate release gate. Automated
checks cover axe A/AA rules on inventory, conflict, and Reference views, and
keyboard access to the narrow-screen results grid; they do not establish WCAG
conformance or replace assistive-technology testing.

The interface currently uses Fluent UI Blazor v4 as specified by the UI design;
the upstream package states that v4 receives security fixes only. Reassess
v5 component parity and migration before release.

**Depends on:** 1-2. **Exit:** An authorized user can register, find, edit,
and retire an inventory record through the UI; unauthorized users cannot
access or change restricted details. Tests cover profiles, taxonomy,
sanitized vendor selection, concurrent edits, accessibility and errors,
plus fresh and upgrade database paths. Graph-dependent portions are verified
in tasks 4-5. The separately tracked manual review must be completed before
release; this development milestone does not claim WCAG conformance.

### 4. Dependency graph and status engine

Build the production graph against inventory nodes in small vertical slices:

1. Define provider-to-consumer direction, applicable approval states,
   HostedOn semantics, status-source and history contracts, and retirement
   rules before implementing their persistence. Resolve the open decisions
   below; do not silently inherit the demo model's behavior.
2. Add dependency domain types, indexed PostgreSQL mappings, EF migrations,
   and DBA-run upgrade scripts. Implement create, read, edit, and removal
   through thin API controllers and core services. Enforce layer and
   relationship rules, duplicates, self-links, and cycle prevention under
   concurrent writes. Coordinate graph, authorization, and retirement
   mutations using a consistent transaction/locking strategy.
3. Implement direct and effective status, persistent history, and cycle-safe
   blast-radius computation. Hard and HostedOn relationships carry full
   impact; Soft relationships cap propagated outage at Degraded. Recompute
   affected results on both status-source and graph changes, preserving
   overlapping sources when one source clears, including concurrent changes.
   Do not silently truncate valid graph paths; document and test any approved
   traversal limit.
4. Expose sanitized graph and current status through authorized inventory
   services, including Reference responses. Add authorized upstream selection
   to Quick Register; a failed selected dependency must not leave a partially
   registered node. Apply graph-aware retirement rules to both the dedicated
   retirement action and ordinary lifecycle edits, including concurrent edge
   creation. Do not expose hidden node or relationship details in errors.
5. Add audit records, focused API and browser tests, PostgreSQL concurrency
   and migration tests, and operator documentation. Keep the existing demo
   graph and incidents functioning until their production replacements are
   wired into the corresponding views; decide separately whether fictional
   demo data needs migration.

Use graph-level fixtures or test drivers for simultaneous status sources;
task 5 owns the incident lifecycle and its integration with those sources.
Task 8 owns production graph visualization, not the graph engine.

**Depends on:** 1-3; the separately tracked manual review is not a prerequisite
for starting this task. **Exit:** PostgreSQL and API tests cover DAG integrity,
concurrent inverse-edge and retirement races, hard/soft/HostedOn propagation,
graph changes, overlapping sources and history, access sanitization, and fresh
and upgraded databases. Browser tests exercise dependency selection and
conflict handling. Measure the documented <200 ms recursive-query target on
a recorded representative dataset and stated test conditions.

### 5. Incident and maintenance workflows

Build the outage lifecycle on the production graph: planned and unplanned
outages, severity/frequency selection, affected nodes, updates, resolution,
impact snapshots, maintenance conflict preview, and the "Not Actually
Affected" correction workflow. Add owner health-check requests and responses,
including the missed-affected-system workflow. Establish the control-record
schema and persist the intent to notify in the same transaction as relevant
changes; task 6 supplies durable dispatch, retries, and delivery. Until then,
test request/response behavior without claiming email delivery is complete.

**Depends on:** 2-4. **Exit:** An incident administrator can record, update,
and resolve an outage; the correct impact and history survive restart and
remain visible only to authorized users. Integration tests cover overlapping
incidents, health-check authorization, and maintenance conflicts; end-to-end
delivery of health-check requests is verified in task 6.

### 6. Durable notifications and background worker

Add the worker and extend the control records established in task 5. Persist a
dispatch record with each relevant domain change; claim work safely across
workers, deduplicate, retry with backoff, recover stuck jobs, and record
outcomes. Send consolidated outage notifications to affected owners,
respecting subscriptions and mutes.
Dispatch health-check broadcasts and other required messages through the
same durable mechanism. Verify transaction boundaries with the task 5
outage and health-check flows rather than treating enqueue as delivery.

**Depends on:** 3-5. **Exit:** Integration tests demonstrate atomic enqueue,
concurrent claiming, retries, deduplication, recovery after worker restart,
and health-check notification delivery. Measure dispatch against the
documented latency target under stated test conditions.

### 7. Public status and out-of-band publication

Create a mobile-friendly, unauthenticated static status page and publish it
through the durable worker. Export only sanitized Public + Prod services and
keep the last successfully published artifact available during campus or API
outages. Transactionally enqueue publication when relevant status or public
inventory data changes. Verify the page and publication meet the documented
accessibility, latency, and resilience targets.

**Depends on:** 2, 4-6. **Exit:** Tests prove restricted, internal, and
non-production data cannot enter public artifacts and that publication
recovers from transient failures.

### 8. Operational views and usability

Complete service-desk triage with root causes, ownership, contacts, aliases,
ticket routing, and knowledgebase links. Add the personalized dashboard,
application catalogue, integrations view, outage calendar, and maintenance
banners. Implement the layered flow and graph views, impact/contact popup,
email hand-off, and relevant exports. Extend the shared UI wrappers established
in task 3 rather than waiting until this step to make earlier workflows
accessible. Apply 30-60 second stateless polling and visibility-based
resynchronization to production operational views. Verify WCAG 2.1 AA,
including non-color status indicators.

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
contracts are stable; validate tenant setup, token and user mapping, and
integration access early to avoid a late deployment blocker. Enforce
API-managed mode on the server and apply the documented UI feature locks;
resolve whether any other locks also require server enforcement. Replace the
development-only host boundary with a separately secured production hosting
configuration. This work must be complete before deployment or institutional
data use. **Exit:** Real identities and machine clients are tested for
authentication, authorization, revocation, denial, and provisioning;
API-managed mode is enforced on the server, and impersonation cannot be
enabled in production.

### 10. Release hardening and deployment

Complete audit logging, data hygiene, configurable label and custom-field
administration, and the CI/release pipeline. Add build, unit, PostgreSQL,
browser, and dependency checks incrementally as features land; this step
closes remaining coverage and operational gaps rather than starting testing.
Implement the documented development orchestration and container deployment,
including worker, production health/readiness checks, configuration and
secrets handling, observability, backup, restore, and operator documentation.
Inventory readiness must check its own database and schema, not just the demo;
add checks as production-facing components are introduced rather than relying
on the demo readiness check until release.

**Depends on:** 1-9 for the proposed initial release. **Exit:** Run an
end-to-end release exercise with production authentication, least-privilege
database access, failure/recovery tests, security review, accessibility checks,
and measurements against the applicable reliability and performance targets.
No release or use of institutional data is permitted with demo impersonation.

## For analysis

These are decisions for the product owner and stakeholders, not completed
implementation tasks. Record the selected approach and evidence before
starting the dependent work.

- [ ] **Taxonomy defaults:** Re-analyze whether production defaults are needed
  and define an original or appropriately licensed set of dropdown values and
  label overrides that can be distributed. Record the provenance and rights
  of any included third-party material. Fictional test fixtures are not
  production defaults and must not be presented as official framework data.
- [ ] **Creation scope:** The security design describes partner access to Layers
  1-2 and says never Layer 3 BusinessCapability; the current implementation
  excludes the entire business layer. Confirm the intended BusinessService
  boundary before extending creation.
- [ ] **API-managed edges:** The security design says API-managed mode locks human
  node and edge mutations, while the UI design makes edge locking configurable.
  Resolve the policy and ensure both UI and API enforce it in task 9.
- [ ] **Status model:** The data model describes materialized effective status and
  historical status rows. Confirm the authoritative current-state and history
  representation, overlapping-source behavior, and transaction boundaries
  before task 4's schema and task 5's incident integration.
- [ ] **Edge approval and HostedOn:** Define which approval states affect
  propagation and cycle checks, who can approve relationships, and the
  provider/consumer direction for HostedOn. The UI's visual host placement
  must not reverse the operational dependency direction.
- [ ] **Graph-aware retirement:** Define which active or historical connections
  block retirement, the handling of existing retired nodes, and what an
  unauthorized user may learn from a conflict. Apply the same rule to every
  retirement path.
- [ ] **Record deletion:** The data model specifies soft deletes for core records,
  while the UI design describes a limited administrative hard-delete tool.
  Resolve retention and safe-cleanup rules before implementing such a tool;
  task 3 retirement must not depend on physical deletion.
- [ ] **Public data boundary:** Public visibility does not make the authenticated
  inventory API anonymous. Confirm the public projection and publication
  contract for task 7, preserving the Public + Prod restriction.

## Requires manual review

- [ ] Complete task 3's manual WCAG 2.1 AA review using keyboard and assistive
  technology across inventory registration, search, details, editing,
  retirement, Reference access, validation errors, and concurrency conflicts.
  Check focus order and visibility, announcements, zoom/reflow, and contrast;
  document results and resolve findings before release.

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
