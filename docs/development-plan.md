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
- [x] [4. Dependency graph and status engine](#4-dependency-graph-and-status-engine)
  - [x] Define graph, approval, status-source, and retirement rules.
  - [x] Persist and authorize dependency relationships; prevent concurrent cycles.
  - [x] Implement direct/effective status, history, and blast-radius computation.
  - [x] Connect inventory status, dependency selection, and graph-aware retirement.
  - [x] Verify concurrency, authorization, migrations, and performance.
- [ ] [5. Incident and maintenance workflows](#5-incident-and-maintenance-workflows)
  - [x] Implement persisted outage, impact, maintenance-preview, and health-check workflows.
  - [x] Add transactional notification intent and PostgreSQL workflow tests.
  - [ ] Confirm the severity/frequency status matrix with the product owner.
- [x] [6. Durable notifications and background worker](#6-durable-notifications-and-background-worker)
- [x] [7. Public status artifact and app preview](#7-public-status-artifact-and-app-preview)
- [ ] [8. Operational views and usability](#8-operational-views-and-usability)
- [ ] [9. Production identity and integration boundary](#9-production-identity-and-integration-boundary)
  - [ ] Implement real Microsoft Entra ID authentication for the web app and API.
- [ ] [10. Release hardening and deployment](#10-release-hardening-and-deployment)

Mark a step complete when its exit criteria are met. Completed steps establish
their stated foundation, not every later feature that builds on it.
Task 3's manual accessibility review is tracked separately under
[Requires manual review](#requires-manual-review) and remains a release gate.

This is the proposed development order from the current application to an initial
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

The current .NET 10 application uses the inventory schema and authorized
inventory API for operational views, dependencies, status and incidents. Its
old simulated dashboard and data model have been retired. The pre-release EF
migration chain was replaced by an inventory baseline; subsequent additive
migrations preserve databases on that baseline. Older development databases
are not automatically converted.

Local persona impersonation remains development-only and loopback-only. It is
not authentication; use fictional data only in an isolated environment.
Implementing Entra ID is a tracked task and a release prerequisite, not an
optional production alternative. Manual accessibility review remains open.

Follow the [coding standards](./coding-standards-accord.md): controllers
validate transport input, call `Accord.Api.Core` services, and map results;
Razor components and code-behind call injected services in
`Accord.Web.Core/Services` rather than making HTTP requests directly.

For each new slice, add focused tests, authorization checks, accessible UI
states, required audit records, documentation, and DBA-run migrations as
appropriate; do not defer these basics until release hardening. New
authorization-sensitive mutations and provisioning paths must coordinate with
the existing inventory mutation lock, including soft-deletion and revocation.
Keep impersonation explicitly development-only until task 9 replaces or
isolates it.

The fresh baseline passed standalone Compose startup, rollback and
data-preservation checks, the administrator update-page browser check, and the
inventory browser workflow. The earlier scheduled-outage count failure was
caused by an active mute-test fixture with no activation timestamp. Recording
the activation keeps that outage out of the worker's due queue without
changing production scheduling or its transition-count assertions. All 58
tests passed serially on a fresh PostgreSQL 16 database with Mailpit enabled
(zero failures or skips).

## Development order

### 1. Inventory foundation

Create `Accord.Domain` with the required node, layer, environment, lifecycle,
criticality, visibility, and health types. Introduce the production-oriented
node schema, PostgreSQL mappings and migrations, UUIDv7 IDs, concurrency and
soft-delete rules, and DBA-run deployment scripts without runtime DDL.

Model org units, people, groups, owners, and node grants sufficiently to
support authorization and inventory. The simulated model has been retired and
its data is not automatically imported into inventory. See
[inventory database operations](./inventory-database-operations.md).

**Exit:** A fresh database and an upgrade from the supported previous schema
work; constraints, data preservation, and rollback or recovery procedures are
tested against PostgreSQL.

### 2. Federated authorization and visibility

Implement group membership, org-unit-scoped creation, cumulative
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
custom presets, framework tagging, label overrides, and custom-field display
and editing are implemented. Optional test fixtures provide fictional preset and
framework-tag examples, not official COBIT or CAUDIT data. Presets are selected
from a dropdown; active framework tags are currently selected using checkboxes.
Production defaults are outside task 3 and are tracked in the analysis list.
CSV import now resolves org-unit and owning-group names rather than IDs.
Administrators must explicitly confirm every missing org unit before the
transaction creates it as a root unit; unknown groups remain validation errors.
The solution build and focused import browser/API checks passed.
Registration and overview editing now group mandatory, technical environment,
and business fields, with provisional kind-specific defaults and a show-hidden
control that preserves values. Readable summaries omit empty fields while
retaining false and zero. The solution build, focused field-visibility and
read-only profile checks, and full inventory browser workflow passed. These
defaults remain subject to product and accessibility review.
Custom-field administration has also been implemented as part of task 10's
scope; the remaining task 10 release gates are still open. Manual accessibility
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
   rules before implementing their persistence. **Implemented:** provider
   means source and consumer means target, including host-to-hosted for
   HostedOn; only Approved edges propagate status, while all active edges
   block cycles and retirement. SystemAdmin and GovernanceAdmin may approve
   edges. Direct sources and effective status are stored separately with
   transition history; active edges block retirement, while ended edges remain
   historical. The corresponding analysis-list decisions are resolved below.
2. Add dependency domain types, indexed PostgreSQL mappings, EF migrations,
   and DBA-run upgrade scripts. Implement create, read, edit, and removal
   through thin API controllers and core services. Enforce layer and
   relationship rules, duplicates, self-links, and cycle prevention under
   concurrent writes. Coordinate graph, authorization, and retirement
   mutations using a consistent transaction/locking strategy. Edge edits use
   PostgreSQL row versions; changes return the edge to Proposed so its changed
   definition must be approved before it propagates status.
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
   graph and incidents functioning until their inventory-backed replacements
   are wired into the corresponding views. The simulated paths are now retired.

Use graph-level fixtures or test drivers for simultaneous status sources;
task 5 owns the incident lifecycle and its integration with those sources.
Task 8 owns production graph visualization, not the graph engine.

**Implemented and verified:** Domain and persistence types, authorized
edge/status APIs, cycle prevention under the mutation lock, source/effective
status recomputation, history, Quick Register dependency selection, row-versioned
edge editing with reapproval, and graph-aware retirement are in place. The
migration scripts applied to a fresh database and were safely rerun; an upgrade
preserved fixture data. All 18 inventory PostgreSQL tests, including Hard and
HostedOn propagation and edit conflict cases, and the API and browser smoke
checks passed.

Dependencies may now be created or imported against already-retired endpoints;
readable component pages flag those relationships for review without disclosing
reference-only lifecycle information. Active edges still prevent transitioning
an active node to retired, and cycle checks remain in force. Normal dependency
layer checks remain in force; explicit hosting is not restricted by type pair. The
solution build, focused import/API/browser checks and full inventory browser
workflow passed.

Administrator-managed component type pairs define hosting defaults, not
restrictions: matching imported dependencies become approved hosting
relationships, and editors suggest hosting for matching endpoints while
allowing overrides. Approval and cycle checks still apply to manual changes;
reference-only relationship types are redacted. Hosting propagates full status
only after approval. Changes to types or defaults do not invalidate existing
hosting edges.

Existing dependencies are unchanged unless an administrator reviews and
selects matching approved hard dependencies for conversion. Conversion retains
approval and equivalent status propagation, audits each change, and rejects
stale selections. Soft or unapproved relationships require individual review.
The additive migration preserves existing nodes and dependencies; renamed
built-in types require administrators to review and add defaults.
The solution build and nine focused PostgreSQL authorization and graph tests
passed, along with hosting editor and reconciliation browser checks. Fresh
initialization and repeatable upgrade from the prior baseline, including
renamed types and existing data, were checked in isolated PostgreSQL.

The recursive status query was measured on PostgreSQL 16.13 against a synthetic
10-layer DAG with 10,000 nodes, 90,000 approved edges, and one active outage
source. Three `EXPLAIN ANALYZE` runs measured 14.6 ms, 15.6 ms, and 19.7 ms for
the recursive query itself, below the <200 ms target. This synthetic check
records query conditions but is not a production workload or full request-latency
benchmark.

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

**Implemented and verified (task 5 baseline):** Production inventory now has
planned and unplanned outage creation, versioned edits, activation and
resolution, timeline updates, severity/frequency-driven status sources,
persisted impact snapshots, source-specific "Not Actually Affected"
corrections, maintenance conflict preview, owner health-check requests and
responses, and authorized incident views. Migration `014` adds the domain and
dispatch-control tables. The control record is inserted atomically with each
relevant change; task 6 is still required to deliver it. Fresh installation,
idempotent rerun, and upgrade preserving the fixture's three nodes and four
users passed on an isolated PostgreSQL 18.7 database. All 21 PostgreSQL
integration tests, including overlapping outage correction, status history,
health-check authorization, and maintenance conflict scoping, passed. The full
solution build passed with zero warnings, and EF reports no pending model
changes. The browser/API smoke host at `127.0.0.1:5187` was already active, so
it was not disturbed and those smoke scripts were not run against it.

Task 5 remains open because the source requirements specify a 3-by-3
severity/frequency picker but no status mapping. The implementation provisionally
maps `severity * frequency < 4` to `Degraded` and `>= 4` to `Outage`; the
product owner must confirm or replace this policy before the task is declared
complete. Task 6 now provides the scheduled start/end processing; the unresolved
matrix does not block work on durable notification dispatch.

### 6. Durable notifications and background worker

Add the worker and extend the control records established in task 5. Persist a
dispatch record with each relevant domain change; claim work safely across
workers, deduplicate, retry with backoff, recover stuck jobs, and record
outcomes. Send consolidated outage notifications to affected owners,
respecting subscriptions and mutes.
Dispatch health-check broadcasts and other required messages through the
same durable mechanism. Process due planned-outage starts and ends so
scheduled status transitions do not depend on a user request. Verify
transaction boundaries with the task 5 outage and health-check flows rather
than treating enqueue as delivery.

**Depends on:** 3-5. **Exit:** Integration tests demonstrate atomic enqueue,
concurrent claiming, retries, deduplication, recovery after worker restart,
and health-check notification delivery. Measure dispatch against the
documented latency target under stated test conditions.

**Implemented and verified:** `Accord.Worker` claims durable control records
atomically with PostgreSQL `FOR UPDATE SKIP LOCKED`, applies capped exponential
backoff and dead-lettering, recovers five-minute leases, and records
per-recipient notification outcomes. Outage/health-check emails are consolidated
by recipient, honor node preferences and outage mutes, and deduplicate repeated
processing by dispatch/recipient/channel. The worker processes due scheduled
outage starts and ends under the inventory mutation lock and records an
explicit configured service-user audit actor. Migration `015` adds queue state,
notification logs, preferences, mutes, and scheduled activation time; its
idempotent script passed on a fresh database and as an upgrade preserving the
existing inventory. The solution builds with zero warnings, EF reports no
pending model changes, and all 29 inventory/worker tests (including PostgreSQL
and Mailpit integration) pass. Those tests cover atomic rollback, concurrent
claims, backoff, dead-lettering, reprocessing deduplication, lease recovery,
notification preferences/mutes, health-check delivery, scheduled transitions,
and the P-04 sub-60-second target by one local worker. The
`SmtpEmailDispatcher` also successfully delivered through local Mailpit; no
external SMTP credentials or provider were used. SMTP delivery is at-least-once
across a process crash after remote acceptance but before the success log
commits. Teams and CDN publication remain later tasks.

### 7. Public status artifact and app preview

Generate a mobile-friendly static status page through the durable worker.
Export only sanitized Public + Prod services, and transactionally enqueue
publication when relevant status or public inventory data changes. Store the
HTML artifact in a private local folder. The app preview must fetch sanitized
data from an authenticated API and render it as app UI; never serve the
generated HTML directly from the app.

**Depends on:** 2, 4-6. **Exit:** Tests prove restricted, internal, and
non-production data cannot enter the artifact or preview; enqueue shares the
domain transaction; atomic file replacement preserves the previous artifact on
failure; and the app preview is accessible and authenticated.

**Implemented and verified:** The worker filters to active Public + Prod
services with a public display name and writes a self-contained accessible
HTML page to `src/Accord.Api/App_Data/PublicStatus/index.html` by default.
Replacement uses a same-directory temporary file and atomic rename, while
pending publication work is coalesced. Status, visibility, retirement, and
public-data changes enqueue transactionally. The authenticated
`/api/public-status/preview` endpoint returns only public display names and
effective statuses; `/public-status-preview` renders an accessible table in
the Blazor app without loading the generated HTML. PostgreSQL tests verify the
projection, escaping, transactional enqueue, coalescing, retry/last-artifact
preservation, and a local sub-60-second write. External static hosting and
out-of-band availability are deliberately deferred; this local artifact does
not satisfy the CDN availability target or establish a production page-load
measurement. Verification passed: the full solution builds with zero warnings;
33 inventory/worker tests pass and the Mailpit-only test is skipped without
`MAILPIT_SMTP_HOST`; a fresh database applied migrations through `016`, the
`016` script reran idempotently on fresh and upgraded databases, and EF reports
no pending model changes. A subsequent browser check against a fresh isolated
API/Web host and a disposable fictional database verified authenticated preview
rendering, anonymous API denial, public-only data, and an automated
accessibility scan. This does not replace manual accessibility review.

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

**Implemented baseline:** `/operations`, `/service-desk`, and `/triage` provide
an API-backed operations workspace. The fictional demo triage was retired.
The workspace includes visible owned services, health-check summaries,
searchable visible inventory, catalogue and integration summaries, outage and
maintenance details, authorized contact hand-off, opt-in owner-contact impact
exports, per-outage notification mute controls, and a selected-service
dependency view. Operational projections omit direct status, support routing,
aliases, knowledgebase links, profiles, and owner details for Reference-only
records. Refresh runs every 30 seconds while the tab is visible and on
visibility restoration. Focused PostgreSQL tests cover owned-service
visibility, Reference-field sanitization, and authorized/expired mute state.
The full inventory suite passed serially against a fresh database: 35 passed,
one Mailpit-dependent test skipped because `MAILPIT_SMTP_HOST` was not set.
The complete solution build passed with zero warnings and errors; JavaScript
syntax and `git diff --check` passed. The browser smoke workflow also passed
against an isolated fresh API/Web host and disposable fictional database,
including accessibility automation, mobile reflow, API error recovery,
visibility resynchronization, polling, and CSV initiation.

A subsequent UI slice added a responsive Fluent header and shared navigation,
non-color status badges, and initial `/catalogue` and `/integrations` views.
The directories use authorized operational records, search, selected
permitted profiles, visible-tab polling, and clear retained details on
authorization expiry. Operational freshness now records the last fully
successful refresh. The navigation takes visual direction from the supplied
dark workspace reference; the full dark theme remains subject to contrast and
forced-colors review. The isolated browser workflow passed with additional
status-label, directory authorization, navigation-focus, and automated
accessibility checks. The solution build passed with zero warnings and errors
using `-p:EnableSourceControlManagerQueries=false`: the SDK's SourceLink task
rejects this checkout's SHA-256 Git revision when that option is omitted.

A dedicated `/outages/calendar` route now renders authorized outages in a
monthly grid and chronological list, with local time-zone information,
visible-tab polling, and explicit handling of missing end times. It does not
claim to check the unavailable academic calendar. The isolated browser suite
passed calendar overlap, month navigation, access expiry, transient failure,
mobile reflow, and automated accessibility checks; the solution build passed.

The dedicated directories now support filtering by effective status and
stable ascending or descending sorting by name or displayed status. Searches
also match the displayed Operational and Unknown labels. The solution build
and isolated full browser workflow passed, including filtering, sorting, and
combined no-match behavior.

A focused graph slice groups direct visible dependencies into business
capability, business service, application, process, and unclassified
technology lanes. It provides keyboard-accessible node lists and a six-item
per-lane expansion control, and distinguishes proposed and flagged edges
from approved ones. Dependency-list requests now require Read access to the
selected node; invisible endpoints remain excluded. Operational details and
graph data are cleared on access demotion or authorization expiry. Two
focused PostgreSQL tests, the full isolated browser workflow (including graph
accessibility and access changes), and the solution build passed.
The Linux browser workflow can also run through
`tests/run-inventory-container-smoke.sh` with a network-disabled PostgreSQL 16
container and private Unix socket. The complete workflow passed in that
configuration; an intentional browser-launch failure also confirmed cleanup
of its test container and temporary files.

The catalogue and integration tables now use a dedicated authorized
projection for their profile columns, including a WAF filter. Reference-only
records serialize only the four permitted stub fields. Three focused
PostgreSQL authorization tests, the containerized browser workflow, and the
solution build passed.

The operational endpoint now also serializes Reference-only records as exactly
those four stub fields. Readable records retain owner information, including an
empty list when no owners exist. Two focused PostgreSQL tests, the containerized
browser workflow (including a Reference demotion), and the solution build
passed.

Directory filters now cover application target state, vendor and
internet-facing status as well as integration interface type and direction.
Filters use only readable profile data and can be reset together. The
containerized browser workflow verified combined filters, unavailable and
Reference-only values, reset behavior, and the solution build.

A selected-service Network / Request table now shows recorded traffic
direction, protocol and port, with explicit unrecorded or unavailable states.
Relationship notes and network metadata are withheld unless both endpoints
are readable; the editor is unavailable for redacted relationships. The
encryption field is not yet modeled. The focused PostgreSQL authorization
test, full containerized browser workflow including accessibility checks,
and solution build passed. An initial PostgreSQL test attempt timed out;
the focused retry passed.

Readable directory detail panels now show application vendor, assessment,
recovery and support fields and the integration assessment score. The
containerized browser workflow verified these details and the existing
Reference-only restrictions; the solution build passed.

A dedicated `/dependencies` view initially provided a Cytoscape/Dagre map and
synchronized keyboard-accessible tables for dependency and network/request
relationships. Its server-authorized snapshot was explicitly partial above
500 visible nodes or 2,000 visible edges; the diagram fell back to tables
above 150 displayed nodes or 400 displayed edges. Relationship metadata is
redacted when either endpoint is Reference-only. Five focused PostgreSQL
tests covered authorization, revocation, redaction, and both snapshot limits.
The focused browser checks covered both diagram limits, graph/table selection,
visibility refresh, accessibility automation, mobile reflow, load failure,
and authorization expiry; the complete inventory browser workflow and
solution build also passed. A PostgreSQL container startup failed during one
attempt; the runner now checks for an exited container and bounds readiness
checks, and the focused run passed afterward.

A nullable component-profile classification now separates hosted services
from compute/OS hosts in the focused six-lane view. Unclassified or
Reference-only technology remains in an explicit unclassified group, and
degraded or Tier-1 nodes are prioritized before lane overflow. Older profile
clients that omit the new field preserve its existing value. The solution
build, two focused PostgreSQL profile/authorization tests, repeat application
of the additive upgrade script, and the isolated browser workflow passed.
Browser checks covered lane order, overflow, Reference-only classification,
a direct technology-to-capability edge, and profile save/reload/clear.

The layered flow now labels relationships and distinguishes proposed, flagged,
and approved soft dependencies. Its text alternative explains the configured
severity and actual propagation, including full propagation for HostedOn
regardless of severity. The dependency map uses the same HostedOn distinction
and does not imply soft propagation in the network lens. The solution build,
full isolated inventory browser workflow, focused dependency-map browser
workflow, accessibility automation, and JavaScript syntax checks passed.

The layered diagram now dims unrelated visible nodes and relationships while
a node is hovered; its keyboard-accessible text alternative does not depend on
hover. The solution build and isolated inventory browser workflow passed,
including highlighting, reset on pointer exit, and automated accessibility.

The dependency map also offers independently authorized node pages
(150 nodes) and relationship pages (75 edges, with both visible endpoints).
These modes allow browsing isolated nodes and relationships crossing node-page
boundaries one page at a time. Filters apply to the current
page, and concurrent inventory changes can affect subsequent pages. Four
focused PostgreSQL tests covered authorization, revocation, redaction, exact
limits and cross-page edges; the focused browser workflow covered page
navigation, retry, access expiry and accessibility. The solution build passed.
An initial test-container commit stalled on a PostgreSQL WAL write; all four
tests passed on a separate memory-backed disposable database.

The overview limits and diagram fallback thresholds described above have since
been removed. The overview now includes all authorized nodes and relationships,
with a simpler graph layout for larger datasets; optional paginated modes
remain available. Large maps can still be expensive to render. Inventory
details now provide clickable direct-dependency graphs and separate upstream
and downstream lists and add actions. Imported relationships are approved and
propagate status immediately; older proposed imports are unchanged. Manual
relationships still require approval and Write access to the consumer.
The solution build, focused import, inventory and map browser checks, full
inventory browser workflow, and PostgreSQL checks beyond the former node and
edge limits passed.

Approved, readable hosting relationships now appear as nested boundaries in
the dependency map and inventory diagrams. The deepest visible approved host is
chosen for containment, with deterministic tie-breaking; additional hosts remain
links and proposed relationships are not shown as confirmed containment.
An isolated import of the supplied CSV rendered a four-level hosting hierarchy.
Browser checks passed for hosting creation,
approval, rule administration, graph navigation, multiple hosts, redaction,
filtering and large maps, along with dependency terminology and accessibility
automation. Manual accessibility review and production identity remain open.

Readable inventory records now link to an authenticated component status page.
It highlights affected visible upstream components, lists approved indirect
dependencies, and shows authorized scheduled maintenance. Active planned
impact is distinguished from unplanned health impact without exposing
reference-only incident details. The solution build, focused component-status
browser/API checks (including access, maintenance, propagation, error states,
and automated accessibility), and full dependency-map browser regression
passed against isolated PostgreSQL. The public static status page is unchanged.
The component status page now includes 90-day recorded-outage timelines for
readable components, with grey planned maintenance and interactive incident
details linking to each authorized root outage. Green indicates no visible
recorded outage, not verified uptime; reference-only root attribution remains
redacted. Isolated component-status and outage-page browser checks passed,
including overlapping incidents, root links, keyboard access and accessibility.

Main dependency lists and maps now show only approved relationships; proposed
and flagged relationships remain separately reviewable. Solid and dashed
dependency arrows show hard and soft strength, with dotted arrows for redacted
details. Inventory records link to complete authorized upstream and downstream
maps with clickable nodes, and show their recorded propagated-incident timeline.
The solution build, four focused PostgreSQL authorization and pagination tests,
and isolated dependency-map, dependency-management, terminology and
component-status browser checks passed. Timeline green still means no visible
recorded outage, not measured uptime. Existing manual accessibility and
production identity gates remain open.

Catalogue and integration list actions now open the authorized inventory
record directly. The redundant “Dependency” arrow label was removed while
line styles and hosting labels remain. The solution build, focused directory
and dependency-map checks, and full isolated inventory browser workflow passed.

Inventory status changes now use outages or maintenance, with past start and
end times supported for historical incidents. Existing manual status history
is retained and active legacy sources can be explicitly cleared. Inventory and
component status pages show 90- and 365-day recorded uptime; planned periods
are excluded and overlapping visible unplanned incidents and legacy manual
periods are counted once. Catalogue rows highlight non-healthy status and link
to component status. The solution build, four uptime tests, three isolated
PostgreSQL workflow tests, focused status and catalogue browser checks, and
the full isolated inventory browser workflow passed. These figures reflect
authorized recorded history, not measured availability. Production identity
and manual accessibility gates remain open.

The inventory Outages section now lists authorized current, scheduled and past
incidents affecting the record, including propagated impact, and links to
incident details. Add outage opens the creation form with the component
preselected. The solution build and isolated component-status browser checks
passed, including empty and error states, direct and upstream impacts,
unrelated-incident filtering, access redaction and creation navigation.

The mapped IT analyst persona can manage nodes across departments, approve
partner changes and dependencies, and soft-delete unlinked records without
outage history. Partner saves enter review without changing lifecycle or
access. The solution build and isolated analyst and database-update browser
tests passed, including stale reviews, denied access, dependency guards,
rollback and retry. Apply InventoryReview through the normal backed-up update
process. This is demo impersonation, not production identity.

System administrators and IT analysts can now launch scoped in-app governance
campaigns and monitor pending approvals, attributed partner changes and
responses. My reviews links to current assignments. Confirmation updates
verification; recommendations do not retire nodes. The build and isolated
PostgreSQL browser/API workflow passed for all five personas, including
revocation, stale/duplicate responses, progress and deletion guards. Apply
GovernanceCampaigns through the backed-up update flow. Email campaigns and
scheduled dispatch are not included.

Role-specific landing pages and navigation now separate personal services,
triage, notifications/exports and layered flow. Inventory editing keeps
saved profile values stable during input. Outage details replace the list
and gate actions by role and component access. The solution build, all five
demo sessions, focused outage checks and full isolated inventory browser
workflow passed, including automated accessibility and mobile checks.

PartnerOutageAlerts adds an administrator-managed delivery setting and a
fictional demo mailbox. The isolated API/worker/Mailpit test captured six
messages (creation and two distinct updates to two partners), verifying
propagation, deduplication and restricted name filtering. Seven worker and
SMTP checks plus migration rollback/retry passed. The worker must be running;
the check does not establish delivery from a separately deployed instance.

The static public page and authenticated preview share the internal status
layout, worst-first ordering and UTC summary without expanding the public
data contract. Six publication checks and the mobile/automated accessibility
preview workflow passed, including escaping, denied access and failed writes.

Service-desk details now show already-authorized related-incident updates,
directly affected visible records, and incident impact snapshots separately
from current status, without presenting affected records as confirmed root
causes. The solution build and focused browser checks passed, including
chronological updates, empty states and automated accessibility.

Active mapped ServiceDesk users can now read authorized outage health-check
responses, without receiving incident-management mutation permissions.
Responses require Read access to the direct outage components and each
returned request node. Triage loads responses on demand, rechecks access on
refresh and clears them on denial; transient failures label retained data as
stale. Three focused incident workflow tests, the solution build and targeted
browser checks passed, including role restrictions, comments, refresh,
access expiry and automated accessibility.

Owner health checks now link to Quick Register with an authorized upstream
suggestion and a fixed return link. The existing server transaction rechecks
the provider and creates only a proposed dependency; the new record is not
directly added to the outage. The solution build and focused browser checks
passed, including invalid context, incompatible kinds, safe return links and
rollback when provider validation fails.

Dashboard health-check links now open only the matching authorized pending
request and show a neutral unavailable state otherwise. Development sign-in
requires returning to the link; production identity remains task 9. Responses
now confirm success, clear request details on access denial, and correctly
submit a selected Fail result. The solution build and focused browser checks
passed, including sign-in and reauthorization, mismatched IDs, denied
submission, Fail/comments submission and automated accessibility.

Dependency creation, editing, diagrams and demo views now consistently name
the upstream provider, downstream consumer, dependency relationship and
dependency strength. Inventory and the layered flow describe relationships
from the consumer's perspective; diagram arrows separately identify
potential status propagation. The solution build, focused browser and
accessibility checks, missed-system browser workflow and two dependency
workflow tests passed.

Inventory now separates browsing, registration, administration and record
details. The authorized list supports search, filters, sorting and client-side
20-item pages; Reference-only results contain only the authorized stub.
Confirmations guard retirement, dependency removal and visibility changes,
and draft warnings protect navigation and record reloads. The solution build,
focused PostgreSQL authorization test, complete isolated inventory browser
workflow, focused redesign and dependency-map browser checks, and JavaScript
syntax checks passed. Browser checks included mobile reflow, automated
accessibility, conflict handling, draft preservation, retry and role access.
The existing application container was not redeployed.

The remaining current screens now include workflow-specific usability
improvements: operations and dependency selections focus their details;
catalogue, integration and outage lists use responsive filters and client-side
pages; outage and demo forms protect drafts and confirm consequential actions;
owner health checks require an explicit result; calendar events link to
authorized details; and the internal public preview can be refreshed safely.
The solution build, focused browser checks for each area, dependency-map
browser checks, demo session/polling regression checks, the complete inventory
and operations browser workflow, and JavaScript syntax checks passed.
Automated accessibility and mobile checks covered the relevant changed views,
but do not replace manual review. These changes have not been deployed to the
running application container.

The shared workspace now uses a dark, screenshot-inspired shell, responsive
grouped navigation, updated forms and tables, themed dependency diagrams, and
dashboard counts derived from authorized data. The build, session, inventory,
administration, and dependency-map browser checks passed, including automated
accessibility and mobile checks. The full inventory workflow passed on retry;
an earlier run timed out during taxonomy preset activation. Several actions use
Fluent controls, but many existing form controls still require migration.

The default dependency explorer now prioritizes unhealthy components, with
search, approved neighbors, backtracking and full directional traces. The
build and isolated map, terminology and component-status checks passed,
including 151 components, keyboard focus, 320px reflow and automated
accessibility. Full maps and paged tables remain available on demand.

#### Task 8 persona passes

The [recommendations](../recommendations.md) use simulated development roles.
The build and isolated `--personas` workflow passed for all five sign-ins:
active incident handoff, latest note, role-gated updates and filtering for
missing owner email. The following checks use that same workflow unless noted.

1. Triage now opens the matching outage. All five sessions verified incident
   details, update permissions and the owned-services shortcut.
2. Record navigation stayed on the component for all five roles. Both
   inventory managers reopened a collapsed editor. Browser helper syntax passed.
3. All roles found outages by direct and propagated components. Type, status,
   return and reset passed, along with the focused outage redesign suite.
4. All roles verified visible direct and propagated impact counts and search.
   The focused outage suite also passed after the impact changes.
5. Inventory status sorting now uses the shared worst-first ranking. All
   roles verified affected-only results and history links. The isolated
   inventory redesign suite passed.
6. Review queues distinguish assignments from pending and reviewed work.
   The partner submitted Needs Update, the analyst saw progress, and
   unassigned roles had no campaign names or actions.
7. Scoped recommendation counts link to the matching decisions. The five
   sessions and focused governance checks passed, including confirmation,
   update and retirement responses, revocation and conflicts.
8. Five roles traced affected neighbors. The isolated map suite verified
   soft and redacted relationships, filters, traces, reflow and accessibility.
9. Inventory, component status and triage can link to a focused neighborhood.
   Five roles tested inventory round trips and refresh; an unknown ID showed
   a neutral unavailable state.
10. Layered cards open authorized neighborhoods via pointer or keyboard.
    The five-role run measured 125% zoom and reset. The full isolated
    inventory and operations suite passed, including hover, network lens,
    lane expansion, refresh, CSV and automated accessibility.

Layered flow now includes service search, health filtering and responsive
fit-to-width. The build and five-role workflow passed with combined filters,
zero results and measured diagram and page widths at 360px.

ConnectionEncryptionRequirement adds an optional inventory declaration to
relationships, not a measurement of traffic. Apply this migration through
the normal backed-up update process. Four PostgreSQL authorization and edit
checks, EF model comparison, database-update failure/retry, creation and
clearing, reapproval, network map and full isolated inventory browser checks
passed. Both endpoints must be readable to see the requirement.

**Local verification:** The solution built with zero warnings or errors.
The isolated session and five-role workflows passed on the latest baseline,
as did the governance, public preview and component status browser checks.
Mailpit captured six messages from the worker: creation and two distinct
active-outage updates for each of the direct and downstream partners.
Restricted component names were excluded. These checks used disposable
infrastructure, not a deployment or a shared database upgrade.

#### Inventory and map follow-up

Run `ACCORD_INVENTORY_MAP_ONLY=1 sh tests/run-inventory-container-smoke.sh --personas`
with the browser configured as for the other isolated checks. All five roles
verified the inventory health counts, combined search and focused map link.
Each pass below includes a solution build and the cumulative five-role check.

1. Review and owner queues passed in combination with health. The inventory
   redesign test also confirmed that hidden ownership is not unassigned.
2. Cross-field inventory lookup passed for names, owners and org units.
3. All five roles returned to the same second page; new searches reset paging.
4. Direct diagram controls passed measured zoom and fit checks in Chromium.
5. Searching record dependencies by opposite endpoint preserved diagram zoom.
6. Local neighbor search combined with affected-only without changing focus.
7. Verified health-first defaults and sorting by visible direct consumers or name.
8. Selection survived both complete-map scope changes. The map suite passed
   large graphs, paged scopes, access expiry, mobile and accessibility checks.
9. Scoped traces passed shortest visible distance, direct-only filtering,
   reversal and reset checks with a two-hop dependency and a separate branch.
10. Optional immediate neighbors preserved the matching connection on the
    diagram and table without crossing trace depth, scope or approval rules.
    Reset and 320px reflow passed.

The final build had zero warnings or errors. Integrated inventory and
Operations, both five-role workflows, dependency map, inventory redesign,
component status and terminology checks passed. The inventory dependency
suite timed out creating a fixture through the API on its first run and
passed unchanged on a fresh isolated retry. No migration is required for
this follow-up. [Recommendations](../recommendations.md) record the role
findings; the [tracker](../improvement-tracker.md) lists each implementation.

**Remaining gates:** Task 8 is not complete. The simulated persona
passes do not replace manual accessibility or human workflow review.
Complete the outstanding Fluent control migration before closing this task.
Production identity and integration testing remain deferred to tasks 9 and 10.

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

**Additional editor progress:** System administrators can manage users and
external subject mappings, org-unit hierarchies, group placement and external
keys, custom-field definitions, and existing taxonomy preset and option details.
Component owners can manage group grants, and writers can edit typed custom-field
values. Group moves preserve memberships and grants; deletion is blocked while
references remain. Required custom fields are enforced when custom values are
saved, not during component registration or CSV import. The solution build,
focused browser/API checks for permissions, conflicts, and preservation rules,
and the full inventory browser workflow passed.
Identity mappings do not provide authentication or synchronization; task 9
and all release verification remain open.

**Depends on:** 1-9 for the proposed initial release. **Exit:** Run an
end-to-end release exercise with production authentication, least-privilege
database access, failure/recovery tests, security review, accessibility checks,
and measurements against the applicable reliability and performance targets.
No release or use of institutional data is permitted with demo impersonation.

## For analysis

These are decisions for the product owner and stakeholders, not completed
implementation tasks. Record the selected approach and evidence before
starting the dependent work.

- [ ] **Severity/frequency matrix:** The requirements provide a 3-by-3 picker
  but no cell values or mapping to `Degraded`/`Outage`. Task 5 currently uses
  the provisional product threshold documented above. Confirm the mapping with
  incident-management stakeholders before treating task 5 as complete.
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
- [x] **Status model:** Effective status is materialized separately from direct
  sources; status-source rows are independently ended, and effective transition
  history is retained. Status and graph mutations recompute under the shared
  transaction lock so clearing one source preserves other active sources.
- [x] **Edge approval and HostedOn:** Only Approved edges propagate status;
  every active edge participates in cycle prevention. SystemAdmin and
  GovernanceAdmin can approve. Provider-to-consumer means host-to-hosted for
  HostedOn.
- [x] **Graph-aware retirement:** Any active edge, in either direction, blocks
  retirement through both lifecycle editing and the dedicated retirement
  action; ended edges remain history and do not block. Authorization is checked
  before returning dependency conflicts.
- [x] **Soft-delete behavior:** Use nullable `DeletedAt` as the soft-delete
  state marker; ordinary lists, searches, and relationship selectors omit
  deleted records. An authorized direct-by-ID detail view may still open one
  and must visibly show that it is deleted, including its deletion timestamp.
  `DeletedByUserId`, where stored, is audit attribution and does not determine
  whether a record is deleted.
- [ ] **Physical deletion:** The UI design describes a limited administrative
  hard-delete tool. Resolve retention and safe-cleanup rules before implementing
  physical deletion; task 3 retirement and soft deletion must not depend on it.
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

## Deferred follow-up task

- [ ] **Analyze external static-status publishing:** After reviewing the local
  artifact, choose and document the external static host/CDN and publishing
  contract, including authentication/secrets, atomic replacement and
  last-good retention, cache invalidation, failure recovery, and operational
  ownership. Then measure P-03/P-04 and validate R-01 out-of-band resilience.
  Do not expose the local artifact publicly before this analysis and its
  deployment checks are complete.

## Working agreement

Deliver each step in small vertical slices with focused tests and directly
related documentation. Preserve working demo behavior while transitioning,
and record any deliberate contract or data-migration changes. Update this plan
as scope decisions are made; completing a step does not by itself establish
compliance with every associated requirement.
