# Accord interface technical specifications

**Status:** Proposed design and implementation specification, not a claim that
the target interface is complete or that all features are approved for release.

**Target:** .NET 10 Blazor WebAssembly and Microsoft Fluent UI Blazor.

**Audience:** Product, UX, accessibility, frontend, API, and test teams.

**Sources:** [User personas](./user-personas-accord.md),
[interface requirements](./interface-requirements-document-ui-accord.md),
[functional requirements](./functional-requirements-document-furps-accord.md),
[security design](./security-governance-design-document-accord.md),
[data model](./data-model-design-document-accord.md),
[development plan](./development-plan.md),
[coding standards](./coding-standards-accord.md),
[container architecture](./development-container-architecture-design-document-accord.md),
[feature overview](./accord-university-feature-overview-itsm-companion-guide.md),
[ITSM co-existence scorecard](./itsm-apm-vendor-evaluation-scorecard-accord.md),
and [database operations](./inventory-database-operations.md).

## 1. Product and delivery boundaries

Accord is a federated service inventory and operational visibility tool that
**complements, rather than replaces, ITSM**. Its interface must help people
understand service health and impact, find the right owners, coordinate
recovery, and maintain authorized records without implying that Accord is a
ticketing system.

This document translates the supplied personas and requirements into an
implementable, accessible Fluent-based experience. **Must** states a target
behavior; **proposed** identifies a design choice for review. Persona roles
describe test scenarios, not automatic grants. The server must determine
current access for each user, record, and action.

### Present state versus target

* The current root page and identity are a local fictional-data demo.
  `/operations`, `/service-desk`, and `/triage` provide a partial API-backed
  operational workspace. Inventory, outage and health-check pages exist.
  Task 8 remains open; the full graph, several dedicated views and manual
  accessibility review are outstanding.
* The interactive app is not production-ready. Entra authentication,
  provisioning and production isolation are task 9; release hardening is
  task 10. Do not use institutional data with demo impersonation.
* The worker writes static public-status HTML to a **private local folder**.
  The authenticated `/public-status-preview` fetches sanitized data and
  re-renders it as app UI. Never serve, iframe, inject, or otherwise expose
  the generated HTML through the app.
* A zero-login, out-of-band public page is the target for Jordan and the
  community. External static-site publishing and its host, security, cache,
  recovery and ownership require the deferred analysis in the development
  plan. The local artifact and preview do **not** satisfy that target yet.
* Executive reporting, Teams, some APIs and
  other functionality below are target or scope-dependent features. Vendor
  vetting and inbound webhooks remain explicitly deferred Phase 2 items.
  Do not advertise unavailable features as working.

The FURPS+ document provides summaries and category counts rather than full
individual descriptions for all 65 requirements. Traceability in this
specification refers to the descriptions actually available; it does not
invent missing requirement details or priorities.

## 2. Persona-driven design

### Shared principles

1. **Orient immediately:** identify the service, current health, scope, and
   last successful refresh before asking the user to act.
2. **Speak to the audience:** present business impact first to nontechnical
   users; expose technical evidence progressively to authorized specialists.
3. **Support the workflow, not a job title:** tailor relevant navigation and
   actions to current server-provided capabilities, not persona names.
4. **Explain causality and uncertainty:** separate direct from effective
   status, live status from incident snapshots, and pending edges from
   approved propagation.
5. **Keep the interface calm:** prioritize urgent changes, avoid duplicate
   notifications, and never rely on color, hover, or a graph alone.
6. **Respect boundaries:** show only authorized data and distinguish an
   Accord action from an external email or ITSM hand-off.

### Persona-to-interface and acceptance matrix

Roles and goals are taken from the [persona source](./user-personas-accord.md).
Representative group membership is illustrative and must not be hardcoded.

| Persona | Role and main need | Interface response and representative acceptance journey |
| --- | --- | --- |
| **Marcus Vance**, senior systems engineer | `IncidentAdmin`; fast incident logging, blast radius, maintenance impact and owner checks. | From Outages, record an unplanned incident, inspect downstream impact, then request authorized health checks. Measure the source's under-30-second logging goal. |
| **Tanya Kowalchuk**, network administrator | `IncidentAdmin`; caller/callee, protocols, ports, network ownership, and Layer 1 → Layer 3 relationships. | Select Network / Request lens, inspect an authorized port and direction, and navigate a direct infrastructure-to-business-service relationship. |
| **Greg Kowalski**, IT director | `IncidentAdmin`; academic-calendar conflicts, impact/owner CSV and ITSM co-existence. | Review permitted Tier-1 maintenance conflicts, export the authorized impact with explicitly selected contacts, and identify any unavailable calendar data. |
| **Liam Patel**, developer | Standard authenticated user with relevant group grants; integrations, upstream dependencies and maintenance. | Inspect two separately modeled directional integration processes with frequency, volume and SLA metadata; see authorized upstream maintenance on My Services. |
| **Priya Nair**, departmental IT coordinator | Scoped `FederatedPartner`; simple registration, Reference-only links, consolidated alerts and impact correction. | Register an authorized departmental app without audit jargon, select a sanitized provider stub, and review a consolidated alert with authorized correction and missed-system paths. Measure the under-two-minute goal. |
| **Samira Al-Mansoor**, service desk lead | `ServiceDesk`; direct/effective status, causes, contacts, routing and health-check comments. | Triage a visible service and read authorized owner Pass/Fail comments in its incident timeline; do not imply she may resolve an incident without the appropriate authorization. |
| **Devon Brooks**, Tier 1 technician | `ServiceDesk`; search everyday aliases, identify KB and ticket queue, hand off. | Find an authorized application by a common alias, see its current health, open the KB, and use an explicitly configured external hand-off. |
| **Elena Rostova**, governance director | `GovernanceAdmin`; taxonomy, labels, custom fields, attestations and single-owner risk. | Configure authorized metadata when those features exist, launch a campaign, and drill into permitted records behind a Tier-1 ownership risk. |
| **Nadia Osei**, cybersecurity analyst | `GovernanceAdmin`; security attributes and network perimeter, plus deferred vendor vetting. | Filter authorized security fields and inspect the network lens. Keep vendor-survey review unavailable until its Phase 2 feature and policy are implemented. |
| **Hannah Bergman**, registrar systems analyst | Standard authenticated user with SIS write grants; integration health, health checks and academic maintenance conflicts. | Locate a registrar integration, review relevant maintenance, and submit an authorized recovery check. |
| **Linda Okafor**, university registrar | Standard authenticated business owner; plain-language registration/grading/transcript health and maintenance. | See whether a business capability is affected, understand the expected maintenance window, and complete an authorized SSO health check without infrastructure jargon. |
| **Dr. David Chen**, associate dean | Standard authenticated business owner; faculty-relevant capabilities and consolidated impact. | Land on faculty-scoped visible capabilities and upstream incident summaries, without unrelated alerts or unnecessary server detail. |
| **Catherine Tremblay**, CIO | Standard authenticated user with executive dashboard Read; Tier-1 mission impact and board-ready continuity/risk summaries. | Identify permitted impacted Tier-1 missions within the source's 15-second goal and export an authorized report once that feature is delivered. Do not grant governance administration solely to show executive information. |
| **Jordan Morales**, student | Unauthenticated public; fast mobile access to Wi-Fi, LMS and registration status over cellular. | On the future externally hosted page, find a plain-language status within the source's five-second goal without SSO or campus network dependency. This cannot yet be validated using the internal preview. |

These are design acceptance scenarios; persona descriptions are not evidence
that a person has tested or approved the interface. In particular, Linda and
David's source profiles have Read access to business capabilities: My Services
must eventually support **relevant authorized services**, not just the
current owned-node list. The precise relevance/subscription and org unit
scope contract requires product and API design; do not infer it from names.

## 3. Application structure and navigation

### Shared shell

Use a persistent Fluent-styled shell for authenticated application pages:

```text
+-- Accord -- environment --------------------------- account / sign out --+
| Navigation      | Breadcrumbs                                          |
| My services     | Page title                     Primary page action   |
| Triage          | Scope, freshness, contextual messages                 |
| Inventory       |-------------------------------------------------------|
| Dependencies    | Main task content, filters and details              |
| Outages         |                                                       |
| Governance*     |                                                       |
| Administration* |                                                       |
+-----------------+-------------------------------------------------------+
```

`*` Display only when the feature exists and the user may access it; a hidden
link is not an authorization control. Provide a skip link, labeled
navigation/main landmarks, one `h1`, meaningful document title, active
navigation state, and focus to the heading after navigation. A global search
is optional until an authorized cross-feature search contract exists.

On narrow screens collapse the navigation behind a labeled button. Open/close
it with keyboard, restore focus to the trigger, and keep the reading order
logical. A non-modal navigation panel must not trap focus. Preserve filters,
current selection and unsaved edits across responsive layout changes. While
demo identity exists, keep its visible fictional-data warning and isolate the
persona switcher to development.

### Routes and compatibility

| View | Proposed target route | Current baseline / migration requirement |
| --- | --- | --- |
| My Services | `/operations` | Owned services, requests and upcoming maintenance. Root provides persona-specific shortcuts; notifications and CSV exports live at `/operations/notifications`, layered flow at `/operations/flow`. |
| Service desk | `/triage`, `/service-desk` | Paged health-first lookup, routing, incident updates and authorized health-check responses. |
| Inventory / detail | `/inventory`, `/inventory/{id}` | Present with searchable, filterable, sortable, client-paged results and progressive-disclosure detail sections. Older UI requirements suggest `/nodes/{id}`; agree on canonical routes and provide tested aliases before changing existing links. |
| Quick Register | `/nodes/quick-register` | Current form is at `/inventory/new`, with authorized `?upstreamNodeId=` context and a fixed return link for owner health checks; legacy `/inventory?upstreamNodeId=` links still open registration. |
| Component import | `/inventory/import` | System administrators can download a CSV template, upload it, review line-by-line validation and import all valid rows atomically. |
| Inventory administration | `/administration/inventory` | Component value, vendor and taxonomy administration is separate from inventory browsing and available to system administrators. |
| Org units and groups | `/administration/org-units` | System administrators manage users, identity mappings, org-unit hierarchy, groups and memberships. Group moves retain members and grants; deletion is blocked while references remain. Identity mappings do not enable Entra sign-in. |
| Customization | `/administration/customization` | System administrators manage typed custom-field definitions and edit taxonomy preset and option labels. Writers edit active custom-field values on component details; stable keys, types and codes cannot be changed. |
| Catalogue / integrations | `/catalogue`, `/integrations` | Dedicated routes include authorized profile columns, status, application posture and profile filters, integration interface and direction filters, and name/status sorting. |
| Dependency explorer | `/dependencies`, `/dependencies?focus={nodeId}` | Health-first neighborhood with one-hop traversal, component history, relationship strength and directional traces. Focus links require a visible node. Picker filters are independent of the affected-neighbors toggle. Full map and tables, paged views, hosting boundaries and network lens remain available under Map scope. |
| Outages / calendar | `/outages`, `/outages/calendar` | Active incidents first, separate detail view, searchable component selection. Incident managers record and resolve outages; owners and writers can correct eligible impacts. Academic-calendar integration remains unavailable. |
| Health checks | `/outages/health-checks`, `/outages/{outageId}/health-check/{requestId}` | Aggregate and authorized pending-request views exist. Development sign-in requires returning to the link; production Entra sign-in is task 9. |
| Status preview | `/public-status-preview` | Authenticated preview shares the static artifact's incident-first list, health banner and UTC timestamp. Both use only sanitized public display names and effective status, not internal history or relationships. |
| Governance / attestations | `/governance`, `/attestations`, `/attestations/{campaignId}` | Partner activity, campaign launch, scoped reviews and responses. |
| Administration | `/admin` | Planned and subject to scope, API and authorization. |

The inventory API returns `orgUnitName` for readable records; reference-only
records omit it. Inventory search requires every word to match a visible
name, kind label, org unit or owner on the same row. Health shortcuts count
all visible items and set the status filter without clearing other filters.
The work queue distinguishes pending reviews and explicitly empty owner
lists, never treating a missing owner field as unassigned. Opening an item
and returning to the list within Inventory retains the page when available.
Each row links directly to its focused map.

Registration and overview editing group fields into mandatory, technical
environment, and business sections. Technology components, applications, and
automated processes show environment, technical contact, and repository fields
by default; applications, business services, and capabilities show solution
type and fit by default. These are provisional presentation choices, not data
restrictions: **Show hidden fields** reveals the remaining fields, and hiding
them or changing kind retains their values. Required fields stay visible.
New records retain the selected default environment even when its control is
hidden. Readable summaries omit empty values, but include false and zero.
An inventory record shows a clickable graph of its directly connected visible
nodes and separate upstream and downstream lists. Each list links to the
corresponding record and offers a separate add action; adding a downstream
relationship requires Write access to the selected consumer. Manually added
relationships remain proposed until approved. Main upstream and downstream
lists and both dependency maps show only approved relationships; pending
relationships remain separately available for review and approval on the
inventory record. The dependency lens uses solid arrows for hard relationships,
dashed arrows for soft relationships, and dotted arrows when relationship
details are unavailable. Hosting retains full propagation regardless of strength.
The relationship table retains text descriptions for accessibility.
Directional map actions open all authorized direct and indirect upstream
providers or downstream consumers connected by approved relationships. Graph
nodes and their accessible table actions open inventory records; unavailable
and reference-only records remain subject to normal access controls.

Readable inventory records link to `/inventory/{id}/status`, an authenticated
component status view. It lists visible approved direct and indirect upstream
components, highlights affected components above the full list, and shows
authorized upcoming planned maintenance. Operational, degraded, outage and
planned-maintenance states have text labels as well as color. Active planned
outages appear as maintenance unless an independent unplanned impact takes
precedence; incident details and reference-only data remain access-controlled.
This view is separate from the public static status page.
The inventory record, component status view, and readable upstream records include 90-day UTC timelines
of visible recorded incident snapshots. Green means no visible outage was
recorded, not verified uptime; planned maintenance is grey, degradation yellow,
and outage red. Hovering, focusing, or activating an affected day exposes
incident times and links to the corresponding root outage. Multiple incidents
and root components are listed separately. Reference-only records do not
expose root-impact attribution or an outage timeline.
The inventory record and status view show recorded uptime over the past 90 and
365 days. Both begin at 100% and subtract the union of visible unplanned
incident intervals and legacy non-healthy manual status periods affecting the
component, including propagated and degraded impact. Planned maintenance is
excluded. Upstream manual history follows currently approved dependencies;
this is recorded history, not a measured availability guarantee.
System administrators and IT analysts can review partner node changes. A
partner save marks the current node for approval without changing its lifecycle,
visibility or dependency approval. Review is an audited acknowledgement, not
a staging area. A later partner edit requires another review. Analysts can
create across org units, edit inventory, approve dependencies, and soft-delete
unlinked nodes without outage history; this role does not grant user, access,
import, taxonomy or incident administration.

The inventory Outages section lists visible current, scheduled, and past
incidents affecting the component, including propagated impact. Its Add outage
button opens the creation form with the component preselected. Incident
administrators record status changes as outages or maintenance,
including past start and end times for already resolved incidents. Legacy manual
statuses remain visible and may be explicitly cleared by an authorized editor;
new manual statuses cannot be set.

The import template uses `Name`, `Kind`, `Component Type`, `Org unit`,
`Owning group`, `Environment`, `Environment Name`, `Criticality`,
`Ownership and Visibility`, `Solution Type`, `Lifecycle Stage`, `Description`,
`Link`, `Dependencies`, `Documentation`, `Tech Contact`, `Fit`, and `Code Repo`,
in that order. The wizard lists active choices and org unit/group names.
Names match case-insensitively and ignore surrounding spaces; an owning group
is optional but must already exist in the specified org unit. Missing org
units are presented individually for confirmation and created as root org
units only when the entire import succeeds. Every proposed org unit must be
confirmed, including on the API. Ambiguous names and unknown groups are errors.
Files must be UTF-8 CSV, at most 1 MB
and 1,000 nonblank data rows, with no multiline fields. Dependency names are
comma-separated, refer to components in the file or inventory, and cannot
themselves contain commas. Imported dependencies are Hard and approved, so
they propagate status immediately; imported nodes are restricted. Previously
imported proposed dependencies are not automatically changed. Dependencies may connect retired
components, including in the import; component pages identify readable retired
endpoints and ask users to review and address the relationship. Lifecycle
information remains hidden for reference-only endpoints. Active dependencies
still block retiring an active component. Links use HTTPS and technical contacts
are email addresses or team aliases, not user accounts. Names are globally
unique, case-insensitively and ignoring surrounding spaces. The server checks
every row and dependency again at import time; an invalid row prevents the
entire transaction. Ordinary creation and renaming follow the same name rule.

Administrators can rename, reorder and deactivate component choices, and add
choices except for the fixed kind and environment behaviors.
Existing records retain inactive choices. Kind and environment choices map to
their existing system behaviors; lifecycle choices map to Proposed, Active,
Retiring or Retired behavior. Criticality tiers are unchanged and are not
configurable here. Management is separate from access visibility.

Catalogue and integration filters use a responsive layout, and their
authorized results are paged in the browser in groups of 20. Selecting a
record moves focus to its details; these pages do not implement server-side
pagination. The dependency map reports filtered visible node and relationship
counts, identifies the current server-authorized page, and moves focus to a
node selected from its table.
The outage workspace groups registration and maintenance preview in expandable
sections, filters and client-pages the authorized outage list, and focuses
selected details. It warns before discarding drafts, confirms resolution and
impact corrections, and clears health-check responses when changing incidents
or when their refresh fails.
Owner health checks require an explicit Pass or Fail selection, retain other
unsent responses after one is submitted, and warn before navigation discards
them. Authorization denial clears retained request details.
The internal public-status preview offers refresh, labels retained data stale
after a transient failure, and clears it on authorization denial; it remains
an authenticated preview rather than the public static site.
The outage calendar offers a current-month shortcut and links each visible
event to its authorized outage details; invalid or unavailable links show a
neutral message.
Development demo management forms use expandable sections and warn before
discarding unsaved entries or signing out. Changing demo partner access
requires confirmation; the demo remains isolated from production identity.

Keep old links working through safe aliases/redirects. Notification links
must require sign-in and reauthorize the target after sign-in; do not
automatically execute an action from a link.

## 4. Fluent UI architecture and visual system

### Component library and boundaries

Use **Microsoft Fluent UI Blazor**, specifically
`Microsoft.FluentUI.AspNetCore.Components`, not a different similarly named
library. The current project pins version `4.14.6`, registers
`AddFluentUIComponents`, and already has `AccordPanel` and `AccordDataGrid`.
The shared workspace uses a dark visual theme inspired by the example
screenshot, including grouped navigation, compact surfaces, and graph colors.
Fluent controls are used in the session and selected workspace actions;
many existing forms and actions still use native HTML and have not yet been
migrated to Fluent components.

Keep the existing pinned version while implementing compatible slices. The
development plan notes v4 is security-fixes-only; upstream's v4 code is
archived. Before choosing v5, evaluate its release/support status, .NET 10
compatibility, licensing, grid/dialog/calendar parity, theme/provider setup,
accessibility, bundle size and migration cost. Do not mix v5 startup examples
with v4 APIs. Use the selected version's official setup for static assets,
providers, icons, and services. The optional Fluent icons package is a
dependency decision, not an already installed feature. See
[upstream repository](https://github.com/microsoft/fluentui-blazor),
[v4 docs](https://v4.fluentui-blazor.net), and
[v5 migration guide](https://www.fluentui-blazor.net/MigrationV5).

Razor and adjacent code-behind own display and interaction state. All
browser-to-API requests go through injected `Accord.Web.Core/Services` using
`Accord.Shared` contracts. Controllers remain thin; server services own
business rules, authorization and transactions. Use semantic HTML when a
Fluent component cannot meet a requirement.

### Shared UI component contracts

Extend existing wrappers; names below describe proposed capabilities, not
claims that components already exist.

| Component | Fluent approach | Contract |
| --- | --- | --- |
| Shell / navigation | Fluent layout, nav and menu | Responsive landmarks, active location, skip link, heading and focus management. |
| `AccordDataGrid` | Existing semantic table wrapper; Fluent grid intended | Labeled region, accessible headers, keyboard navigation, stable sorting/selection, authorized columns and explicit loading/empty/error. Use pagination or virtualization only when needed and tested. |
| `AccordPanel` | Existing Fluent card wrapper | Consistent spacing and heading structure; no nested page-level `main`. |
| `AccordDialog` | Version-appropriate Fluent dialog | Accessible title/description, initial focus, focus containment, cancel/Escape policy, focus return and duplicate-submit protection. |
| `AccordNotification` | Fluent message bar / toast | Inline actionable errors remain visible; brief noncritical success may be polite and transient. Do not use a toast as the only confirmation of a consequential action. |
| `AccordFilterBar` | Fluent search, selectors and buttons | Visible labels, applied filters, reset, keyboard operation and safe URL state where appropriate. |
| `AccordStatus` | Fluent badge/icon and text | Status, context and accessible label together; no color-only health, severity or edge approval. |
| Graph / flow | Cytoscape/Dagre plus isolated interop | Authorized data, cleanup, resize, accessible synchronized list and error/large-data fallback. |

### Visual language

Fluent components use the dark Fluent design theme; the current native
controls and layout use an Accord CSS palette. Converging these on shared
Fluent semantic tokens remains part of the control migration. Design values:

| Concern | Specification |
| --- | --- |
| Type | System UI/Segoe UI fallback, 16 px base and approximately 1.5 body line height; use Fluent typography for page and section hierarchy. |
| Spacing | 4 px base scale: 4, 8, 12, 16, 24 and 32 px; page gutters 16 px on narrow screens and 24–32 px on larger screens. |
| Surface | Neutral canvas, low-elevation Fluent cards, restrained borders and clear sections. Use prominent color for action or meaning, not decoration. |
| Density | Comfortable default; consider a tested compact option for triage/large tables. Do not make information dependent on hover. |
| Theme | The current workspace uses a dark palette. Add a light/dark choice and system preference only after both palettes, forced-colors behavior and contrast are tested. |
| Focus | Visible keyboard focus on every control, grid region and graph alternative; do not remove native outlines without an equivalent. |
| Status | Operational = check + text; Degraded = warning + text; Outage = stop/error + text; Unknown = question/info + text. Scheduled maintenance is separately labeled, not automatically an outage. |

Normal text must meet at least 4.5:1 contrast, large text 3:1, and meaningful
non-text controls and indicators 3:1 against adjacent colors. Icon-only
controls need accessible names; decorative icons are hidden from assistive
technology. Validate status styles in both themes and forced-colors mode.

### Responsive behavior

Proposed breakpoints: compact `<600px`, medium `600–1023px`, wide
`>=1024px`; validate against content, not device names. At 320 CSS px and
400% zoom, surrounding content must reflow without page-level horizontal
scrolling. Wide tables and graphs may scroll within a named,
keyboard-focusable region. Stack forms/filters, place secondary details below
primary content, and keep dialog actions reachable. Aim for 44 × 44 CSS px
touch targets where feasible. Preserve full names and essential content through
wrapping or an accessible reveal.

## 5. Common behavior and security

### State, freshness and polling

Operational pages use stateless HTTP polling every 30–60 seconds while
visible; current default is 30 seconds. Refresh immediately when visibility
returns. Reuse an in-flight request or cancel obsolete work, prevent stale
responses overwriting newer selections, and dispose timers/JS subscriptions
on navigation. Use the inventory endpoints rather than the retired simulated
status endpoint.

Display the time of the **last successful** refresh and a manual Refresh
action. On failure keep permitted previous data only if labeled stale, with
retry guidance; do not turn an error into a successful empty state. A refresh
must not overwrite a form, filter, selection or focus. Announce material
changes politely without reading the whole table every interval. Back off
boundedly on failures; never blindly retry non-idempotent mutations.

Each page and independently loaded panel must specify loading, populated,
empty, no matches, partial/stale, signed-out/forbidden and error states.
Provide safe recovery paths and retain unsaved input.

| Outcome | UI response |
| --- | --- |
| 400 / validation | Display an error summary linked to labeled invalid fields, inline messages and focus to summary on submit. Server validation is authoritative. |
| 401 | Explain expiry, offer sign-in and a safe return route; never replay a write automatically. |
| 403 / hidden or missing 404 | Explain the permitted next step without confirming the existence or name of a hidden record. |
| 409 / concurrency | Explain the safe reason, preserve unsaved input, offer reload/compare where supported, and require explicit retry. Do not expose hidden dependency names or counts. |
| Network / 5xx | Show failure and retry, label retained data stale and show a safe trace identifier if supplied. No production stack traces, SQL, tokens or sensitive payloads. |

Consume the actual API error contract, including ProblemDetails where
available; do not assume every current endpoint has the target shape.

### Access and feature locks

| Context | Interface behavior | Required enforcement |
| --- | --- | --- |
| Public | Future static page only; no anonymous interactive inventory. | Separate sanitized public projection; external publication remains deferred. |
| Reference | Show only `id`, `name`, `node_kind`, `effective_status`. | API must not send richer details in search, graph, exports, errors, counts or pickers. |
| Read | Show authorized profiles, contacts, dependencies and history. | Reauthorize each resource and projection. |
| Write | Offer allowed edits and proposed dependencies. | Server validates access, scope, concurrency and graph invariants. |
| Owner | Offer eligible visibility, grants and retirement controls. | Server enforces owner, graph and retention rules. |
| Privileged role | Show delivered role-appropriate actions. | Enforce actual role and resource authorization server-side; persona membership is not proof of access. |
| API-managed / feature lock | Explain read-only state and source of truth. | Enforce agreed policy on the server as well as UI; edge-lock scope is unresolved. |

Entra OIDC/MSAL and machine-client separation are future task 9 requirements;
never represent local persona impersonation as SSO. Do not put credentials,
tokens or sensitive records into URLs, browser storage, logs or analytics.
Filter and authorize server-side rather than fetching hidden records and
concealing them in the browser.

### Forms, hand-off and exports

Use visible labels, required text, inline field errors and a linked validation
summary. Keep form inputs on validation or version conflict. Disable only
duplicate in-flight submission, not error recovery. Ask before discarding
dirty input. Use transport `DateTimeOffset`, show local timezone, and handle
ambiguous/nonexistent daylight-saving times and invalid intervals explicitly.

An external ITSM link or `mailto:` hand-off appears only when configured and
authorized. Use safe URL schemes and encoded fields, explain that an external
app will open, minimize included data, and do not claim a ticket was created.
Exports use the same authorized scope as the view; optional owner contacts
are off by default and reauthorized at export time. Explain filters and data
freshness. Escape CSV delimiters and formula-leading untrusted values; report
failures rather than silently producing partial output.

## 6. Screen and interaction specifications

All screens inherit the shell, states, accessibility and access contracts
above. Target-only features require supporting server contracts before links
or controls become available.

### 6.1 My Services and executive overview

**Primary users:** Priya, Liam, Linda, David and Catherine.

* Lead with a scope label, last successful refresh, and priority items:
  affected relevant services/capabilities, active incidents, upcoming
  maintenance, and pending health checks. Use plain-English business names
  before technical detail for Linda and David.
* Show owned services where authorized, and design a separate
  relevance/subscription contract for authorized business capabilities and
  faculty scope. The current owned-service endpoint alone does not satisfy
  David or Linda's personas.
* Provide an executive summary of permitted Tier-1 mission impact with clear
  timestamp and drill-down. Catherine's source goal is identification within
  15 seconds; measure it with representative users, not a synthetic API timer.
  Board-ready CSV/PDF and governance metrics depend on approved scope,
  definitions and authorization.
* Display a per-outage mute state only for the current user, with expiry and
  unmute. Explain that outage-email mute does not suppress health checks and
  does not alter anyone's service status. Do not conflate it with an impact
  correction. Attestation links/counts appear only after campaigns exist.
* Distinguish no relevant services, no current disruptions, no pending
  actions, stale data and authorization restrictions.

### 6.2 Service desk triage

**Primary users:** Samira and Devon.

* Provide a single-screen labeled search by visible name, kind, status and
  authorized aliases; show applied filters and scope. Reference-only results
  must not expose aliases or direct status.
* Results show service, kind, direct and effective health when permitted, plus
  a clear detail action. “Restricted” or “Unknown” is not “Healthy.”
* Detail progressively discloses authorized root-cause links, owners,
  contacts, routing queue, support tier, aliases and KB. Display the incident
  timeline and authorized Pass/Fail health-check comments for Samira.
* Devon's external ticket/email hand-off is explicit and configured; show what
  will be sent and do not claim success beyond opening the external tool.
* Explain direct versus propagated impact and label missing cause data instead
  of inventing a root cause.

### 6.3 Quick Register, inventory and integration profiles

**Primary users:** Priya, Liam, Hannah, Elena and authorized maintainers.

* Quick Register targets 5–6 essential fields: name, kind, org unit,
  owning group where required, environment and criticality. Keep an optional
  upstream provider separate. Use only fields actually required by the server,
  Restricted as the default visibility, and plain-language help about who can
  see the record. Test Priya's under-two-minute goal.
* Restrict available creation options to server-authorized org/group scope.
  Partners select vendors by sanitized id/name and providers through
  four-field Reference stubs. Validate `upstreamNodeId` server-side; if
  missing or inaccessible, provide neutral guidance and manual selection.
* Inventory details use overview, appropriate profile, dependencies,
  ownership/access, history and governance sections or tabs. Hide technical
  inputs for `ManualProcess`, `BusinessService`, and `BusinessCapability`.
  Application, integration and component profiles appear only for matching
  kinds; custom fields reflect defined types, permissions and current feature
  support.
* The inventory table displays only authorized metadata; Reference-only rows
  retain the four-field stub and show unavailable contextual fields. Filters,
  sorting and 20-item pages operate on the authorized list already loaded in
  the browser, not on server-side pages. A load failure clears the list and
  offers retry.
* Confirm retirement, dependency removal and visibility changes. Warn before
  discarding form drafts on navigation or a record reload, and retain edits
  after a conflict. Browser confirmations are used in the current baseline;
  manual keyboard, screen-reader and representative-persona reviews remain
  release gates.
* In the operational workspace, selecting a service from a list moves
  keyboard focus to its details. Search accepts the displayed status label as
  well as the underlying status, reports the visible match count, and can be
  cleared. Dedicated catalogue, integration, calendar and map links remain
  available alongside the overview.
* Liam can model each direction of an integration as a distinct
  `AutomatedProcess`, with interface type, direction, frequency, volume, data
  format and SLA window. Do not create bidirectional operational cycles.
* Edge edits retain row version and explain that changed edges return to
  Proposed for reapproval. Show Proposed, Approved and Flagged distinctly;
  only Approved active edges propagate. The server checks duplicates, layers,
  cycles and conflict conditions.
* Confirm retirement explicitly and explain active relationships can block
  it. Preserve history. Authorized direct access to a soft-deleted record
  visibly shows the deletion state and timestamp. Physical deletion is
  deferred until retention and safe-cleanup policy are resolved.

### 6.4 Catalogue and integrations

**Primary users:** Greg, Elena, Liam, Hannah and Nadia.

* `/catalogue` lists authorized `UserApplication` records, target state,
  vendor/contract, posture and routing where access permits.
* `/integrations` lists authorized `AutomatedProcess` records and interface,
  direction, frequency, volume, format and SLA. Support understandable
  filters, sorting, no-match and error states.
* Each directory's **View details** link opens the corresponding authorized
  inventory record rather than a panel below the list.
* Catalogue status links open the component status view. Degraded, planned,
  outage and unknown rows use their respective status colors as well as text labels.
* Nadia's security-field filters require authorized server-side projections;
  an absent or inaccessible value is “Not recorded” or unavailable, never
  silently interpreted as false. On small screens use stacked summaries or
  a keyboard-scrollable labeled table.

### 6.5 Layered flow, graph map and impact/contact panel

**Primary users:** Marcus, Tanya, Greg, Liam, Priya, Samira and Nadia.

* Provide a focused layered explorer and a selectable campus map, limited to
  authorized nodes **and** edges. Controls include search, filters, fit,
  reset, zoom, selection and a visible legend.
* Inventory diagrams share map zoom and fit controls. Searching the record's
  connection list does not change the diagram. In the explorer, filter
  neighbors without changing the center, and order the component picker by
  health, direct consumer count or name. Switching between explorer and full
  map carries the selected component, not a persisted copy of its data.
* Directional traces use shortest visible approved paths from the starting
  component. Direct-only retains the starting component and one-hop nodes
  before applying name, kind and health filters. Direction can be reversed.
  **Include immediate neighbors** adds one hop around original matches only,
  within the current page, direction and depth. Added nodes are labeled as
  neighbors on both the diagram and table and counted separately.
* Six flow lanes, top to bottom: `BusinessCapability`, `BusinessService`,
  `UserApplication`, `AutomatedProcess`/`ManualProcess`, hosted services,
  compute/OS hosts. The component profile has an explicit, optional technology
  sublayer; use an “Unclassified technology” group when it is missing or not
  accessible, without inferring it from other fields.
  Support Tanya's direct Layer 1 → Layer 3 relationship without requiring
  invented intermediate nodes.
* Show 6–8 cards per lane, prioritizing degraded/Tier-1 nodes, with a
  keyboard-accessible “N more” control based only on visible authorized
  records. Draw labeled SVG Bezier connections; dimming on hover or focus is
  supplementary, never the sole way to discover a relationship. Layered
  cards link to the focused neighborhood. Filter the service picker by
  search and health without hiding the current selection. The diagram
  fits the available width or zooms from 75% to 200% and resets to 100%.
* Dependency lens uses provider → consumer. Hard propagates full status; Soft
  caps Outage at Degraded. Proposed and flagged edges are distinguished and
  do not propagate.
* Network / Request lens presents caller → callee, protocol, destination port
  and encryption data only when authorized and recorded. Missing data is
  “Not recorded,” not “unencrypted.” Request direction metadata does not
  create reciprocal operational dependencies. The optional `encryptionRequirement`
  is a single-line description (80 characters maximum), not a credential.
  Read access to both endpoints is required to see it. Edits require Write
  on the consumer and Read on the old and new providers and return changed
  relationships to Proposed. Blank clears the field; omitted or null preserves
  it only when the provider is unchanged.
* Cytoscape/Dagre is not the only representation. A synchronized searchable
  list/table must expose visible nodes, statuses, relationship type,
  direction and approval and support selection/detail with keyboard alone.
  No hidden nodes, edges or counts may be reconstructed from layout.
* The impact/contact panel shows only authorized impacted records and owners,
  distinguishes incident snapshots from live status, supports an explicit
  email and opt-in contact export, and returns focus on close.
* Dispose graph instances, resize observers, event handlers and .NET
  references. Recalculate after resizing and font changes; provide clear
  loading, failure and large-graph fallback states.

### 6.6 Outage declaration, maintenance and recovery

**Primary users:** Marcus, Tanya, Greg, Hannah and Samira.

* Place a prominent “Record outage” action on the outage page. Provide title,
  type, severity, frequency, start/end and affected inventory with optional
  narrative. Measure Marcus's under-30-second source goal with real users and
  defined start/end points.
* Provide an accessible 3 × 3 severity/frequency picker with named rows,
  columns and current selection. The server's current mapping is
  **provisional**; product-owner approval of the matrix remains open. Do not
  label the current threshold as approved policy.
* Maintenance conflict preview must describe its authorized data and
  academic-calendar scope; the persona's Tier-1 registration/grading
  calendar requires a calendar data/ownership contract not established by
  the available documents. Never imply that an unavailable calendar was
  checked. Avoid exposing restricted records through conflict messages.
* Provide a scannable calendar and equivalent chronological list with
  timezone, start/end, type, status and maintenance banners. Distinguish
  Scheduled, Active and Resolved.
* Incident detail includes timeline, authorized root systems, impact
  snapshots, corrections, recovery requests and responses. A permitted
  “Not Actually Affected” correction suppresses this outage's impact at the
  selected node and below; it does not mute email or remove other concurrent
  status sources. Confirm target and effect, and do not offer it to users the
  server has not authorized. Priya's desired self-service correction requires
  policy/UX validation rather than assuming a Reference grant permits it.
* Only authorized users may create, update, activate, resolve or broadcast.
  Show queued notification separately from confirmed delivery; preserve edits
  on version conflicts.

### 6.7 Owner health checks and consolidated communication

**Primary users:** Marcus, Samira, Priya, Hannah and Linda.

* A recovery broadcast targets authorized technical/business owners as
  supported by the server. Consolidate notices per recipient, and give the
  incident administrator a meaningful queued/result state without claiming
  delivery that has not been confirmed.
* A health-check link requires SSO in the target system and reauthorization
  after sign-in. Present only eligible nodes, outage context, a labeled
  Pass/Fail choice and optional comment. Confirm the saved response and
  handle repeat/version conflicts.
* Show authorized responses and comments in the incident timeline for
  Samira. “Add Missed Affected System” opens Quick Register with an authorized
  upstream suggestion and fixed return link. Registration proposes a
  dependency; it does not directly add the new record to the outage.
* Priya's consolidated email can link to review, correction, and missed
  system workflows, but links never directly execute mutations. Clearly
  distinguish per-user mute, authorized impact correction and health-check
  response in labels and explanations.

### 6.8 Public status preview and future public page

**Primary user:** Jordan; authenticated staff review the preview.

* Today, `/public-status-preview` fetches the authenticated sanitized JSON
  projection through a Web.Core service and re-renders public names and
  statuses as Blazor UI. It never loads or serves the private HTML artifact.
  Label it as a preview, not a public service or evidence of CDN availability.
* Future public output must be independently hosted, zero-login,
  mobile-first, and readable when campus SSO/network is unavailable. Display
  plain-language names for eligible active Public + Prod services, status,
  and generation time. Do not require the interactive app or expose internal
  names, credentials or sensitive links.
* Test Jordan's five-second identification goal with representative users on
  a stated mobile/cellular scenario. The separate `<2s` page-load target,
  publication `<60s`, and out-of-band resilience require an implemented
  external publisher and measured conditions; the private artifact cannot
  establish them.

### 6.9 Governance, attestations, administration and import

System administrators and IT analysts launch in-app campaigns for all
non-retired nodes or one org unit. Membership is captured at launch; access
is checked again at review time. Named owners with Read and group editors
can submit one response per node. Only confirmation stamps `last_verified_at`.
Due dates are UTC reminders, not cutoffs. Managers see progress and responses,
all pending approvals and the 100 latest role-attributed partner changes to
current records. Older audit entries without role attribution are not inferred.
Campaign recommendation counts and filtered links include only Needs Update
and Recommend Retire decisions within the caller's authorized review set.
These are submitted responses, not a count of unresolved work.
Email dispatch and scheduled launches are not included.

**Primary users:** Elena, Nadia and Catherine. These are planned or
scope-dependent.

* Governance summarizes authorized ownership/verification coverage,
  configured framework tags and explainable risk criteria, with links to
  visible source records. Define thresholds and aggregation with
  stakeholders; do not reveal hidden records through aggregates.
* Attestations show campaign scope, due date, eligible records and
  Still Accurate & Healthy / Needs Update / Recommend Retire actions with
  optional comments. A retirement recommendation is not retirement.
* Administration separates taxonomy, label overrides, custom fields, vendor
  details, group grants and audit history. Preserve inactive historical tags.
  Resolve rights/provenance before shipping official COBIT or CAUDIT content;
  fictional fixtures are not official presets.
* JSON/CSV import, if approved, presents scoped validation, duplicate/cycle
  errors, explicit commit and per-row results. Do not promise atomicity or
  retry behavior until the API contract defines it.
* Nadia's vendor survey remains Phase 2. Teams sync and executive exports are
  optional or scope-dependent; show controls only when delivered and
  authorized.

## 7. Accessibility, language and localization

Target **WCAG 2.1 AA** for the app and future static page. Automated tests
alone do not establish conformance.

* Use semantic landmarks, heading order, meaningful labels, link text, table
  headers, and `aria-describedby` for hints and field errors. Announce
  important dynamic updates and validation in appropriate live regions.
* Support keyboard-only use, visible focus, correct tab order, skip link,
  dialog focus return and an accessible graph equivalent. No keyboard traps.
  Respect reduced-motion and forced-colors settings.
* Verify 320 CSS px, 400% zoom, text resizing, long labels, and narrow-screen
  focus/scroll behavior. Test touch targets and spacing.
* Prefer “Operational,” “Degraded,” “Outage,” “Scheduled,” “Not recorded,”
  and safe access-level guidance. Explain direct/effective, provider/consumer
  and proposed/approved in context. Present service impact before server
  acronyms for Linda, David, Catherine and Jordan.
* Use **upstream provider** for the record relied on and **downstream
  consumer** for the record that relies on it. Use “Depends on” for the
  relationship and **Dependency strength** for Hard or Soft. In dependency diagrams, arrows show potential status propagation from
  upstream provider to downstream consumer; request direction is separate.
  Proposed or flagged dependencies do not propagate status.
* Use locale-aware dates/numbers, translatable resource strings and active
  institution-defined taxonomy labels, including accessible names and plural
  forms. Do not claim translated UI until supported and tested.
* Manual review must cover keyboard, screen readers and supported browsers,
  contrast, zoom/reflow, dialogs, tables, errors and graph alternatives.
  Record environment, findings and retest evidence; involve accessibility
  specialists and representative users.

## 8. Data and integration contracts

Use injected Web.Core services and explicit Shared DTOs for each feature.
Return distinguishable success, access, validation, conflict and error
results. Add new projections only with server-side authorization and tests.

* My Services needs a defined authorized relevance/subscription scope in
  addition to existing owned-node projections. Do not derive departmental
  membership or executive coverage solely in the browser.
* Triage needs authorized direct/effective statuses, alias search, root-cause,
  support and contact projections. The existing operational projection is a
  baseline, not a complete root-cause API.
* Graph needs authorized nodes and edges, status, severity, relationship,
  approval, request direction and optional network metadata. Define
  partial-visibility and pagination semantics without leaking topology.
* Outage/health-check contracts carry versions, impact-snapshot context,
  permitted responses and notification state; persistence/enqueue and
  delivery are separate outcomes.
* The existing CSV path builds downloads client-side from authorized data.
  A streaming exporter is not assumed to exist. Select any future
  server/export contract based on access, size, formula safety and reporting
  requirements.
* Interop modules are limited to browser capability, graph, layout geometry
  and download tasks; do not implement business rules or authorization in
  JavaScript.

## 9. Verification and acceptance

Record browser, OS, theme, viewport, fixture, role/grants, API version and
date. A screen is not complete until its underlying access rules, interactions,
error states and accessible alternatives are verified.

| Area | Evidence required |
| --- | --- |
| Personas | Exercise each of the 14 journeys in Section 2 with representative users and actual roles. Record task success, failures, confusion and any persona requirement requiring a policy/API decision. |
| Timed goals | Measure Marcus's `<30s` outage, Priya's `<2min` registration, Catherine's 15-second Tier-1 identification and Jordan's five-second status identification. Define starting point, dataset, conditions, sample and success criteria with product; report failures as well as successes. |
| Shell / responsive | Keyboard reaches routes/actions; focus moves on navigation and returns from overlays. Verify 320 CSS px, 400% zoom, desktop and named independently scrollable regions. |
| Accessibility | Automated axe checks of populated, empty, error, Reference, modal and preview states; manual keyboard, screen-reader, contrast, forced-colors, reduced-motion and graph-alternative review. |
| Polling | Observe 30–60 second cadence, no hidden-tab refresh, immediate visibility refresh, stale-response protection, cleanup, and preserved edits/focus. |
| Security | API and browser tests cover each access level, revocation, direct links, search, graph, exports and errors. Reference payloads expose only the four permitted fields; unauthorized actions fail on the server. |
| Graph | Test six lanes and authorized overflow, direct Layer 1 → Layer 3, keyboard/list parity, direction, Hard/Soft semantics, edge approval, partial visibility, resize and disposal. |
| Incidents | Test provisional matrix labeling, planned/active states, scoped conflicts, overlapping sources, corrections versus mutes, authorized health checks and timeline comments. |
| Forms and hand-offs | Test field errors, duplicate submit, stale edit, blocked retirement, deep-link validation, dirty navigation, DST, safe external URLs, CSV quoting/formula safety and optional-contact permission changes. |
| Public status | Independently verify Public + Prod/active filtering and exclusion of restricted/internal/non-production records, authenticated preview, no HTML artifact served by the app, and accessibility. Measure external load, publishing and resilience only after external hosting exists. |
| Performance | Measure the `<200ms` recursive-query and `<60s` dispatch/publication targets with stated datasets, infrastructure and failure conditions; do not present a synthetic local result as production capacity. |

## 10. Delivery sequence and traceability

This is a proposed UI sequence, not a change to the development plan:

1. Validate the persona journeys, outstanding policy decisions and existing
   component version/accessibility baseline.
2. Introduce the shared Fluent shell, tokens and narrow wrappers; migrate one
   inventory/triage slice end to end while preserving current routes and
   development demo warnings.
3. Finish the task 8 operational views, dedicated routes, authorized
   impact/contact flows and full graph/lenses. Track governance links as a
   dependency rather than fabricating a campaign feature.
4. Integrate task 9 Entra identity and agreed API-managed/feature locks, then
   close task 10 manual accessibility, release and observability gates.
5. Prioritize scope-dependent governance, attestations, import, Teams and
   executive exports. Analyze external status publication separately.

Deliver in testable slices, preserving demo behavior until explicit retirement
and data/fixture decisions are made.

| Requirement area | Relevant sections | Important boundary |
| --- | --- | --- |
| F-01–F-05, F-09–F-12 | 5, 6.2–6.5, 6.9, 8–9 | Inventory, graph, governance and taxonomy remain server-authorized; public output also requires environment/lifecycle filtering. |
| F-06–F-08 | 6.1, 6.6–6.8, 8–9 | Outages, notification and public preview; external publishing is not yet delivered. |
| U-01–U-05 | 2, 6.2–6.3, 6.6, 6.8, 9 | Timed usability and public identification require user measurements. |
| U-06–U-09 | 4, 6.5, 7, 9 | Accessibility, graph, impact and email require keyboard and authorized alternatives. |
| U-10–U-18 | 6.1, 6.4, 6.6, 6.9, 9 | Dashboard, calendar, conflicts, alerts, governance, optional Teams, export and catalogues; feature dependencies apply. |
| U-19–U-24 | 6.3, 6.5, 6.7, 6.9, 9 | Vendor survey is deferred; flow, health checks, import, attestations and missed systems need their respective contracts. |
| R-01–R-05, P-01–P-04, S-01–S-05 | 5–9 | Reliability, performance, hygiene and administrative targets need measured evidence and backend delivery. |
| SEC-01–SEC-05, INT-01–INT-05 | 5–9 | Entra, server-enforced locks, machine access and external publication are not all implemented. |
| IMP-01–IMP-02, PHY-01, CON-01–CON-02 | 1, 4, 6.5, 8–10 | .NET/Blazor, graph interop, deployment and licensing constraints; validate dependency and content rights. |

## 11. Decisions and review gates

1. Confirm with product and relevant users the business-service relevance
   scope for Linda/David, executive Tier-1 criteria for Catherine, and the
   persona testing protocols and sample sizes.
2. Confirm severity/frequency mapping, partner creation scope for
   `BusinessService`, and whether/how Priya may request or perform an
   impact correction. Do not conflate correction with notification mute.
3. Define the academic calendar/conflict source and authority, visibility and
   freshness before promising Greg or Hannah a complete conflict check.
4. Resolve the API-managed edge-lock discrepancy between security and UI
   documents, targeted feature-lock enforcement, and any physical-deletion
   retention policy.
5. Select a supported Fluent version after parity, licensing, accessibility
   and migration review. Define technology sublane classification, graph
   limits and partial-visibility semantics.
6. Decide production taxonomy defaults and redistribution rights; confirm
   governance risk formulas, attestation scope and executive report content.
7. Approve a separate external static-site publication design and test
   out-of-band availability. Keep the local artifact private and preview
   re-rendered from sanitized data.
8. Agree release ownership/scope for governance, import, optional Teams and
   executive exports; keep vendor vetting and inbound webhooks deferred unless
   explicitly changed.
