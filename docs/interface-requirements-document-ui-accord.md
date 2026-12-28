# Interface Requirements Document (UI): Accord

**Project:** Open-Source Federated Application Portfolio Management (APM), Blast-Radius Alerting & Dependency-Driven Status Platform for Academic Institutions\
**Version:** 1.0\
**Target Stack:** Blazor WebAssembly (`Accord.Web`), Microsoft Fluent UI Blazor, Cytoscape.js (`cytoscapeInterop.js`), SVG Bezier Overlay (`layeredFlowInterop.js`), Static HTML/JSON Public Status Page (CDN)\
**Companion Documents:** Functional Requirements Document (FURPS+ v3.0); Data Model Design Document (v2.3); Technical Specifications Document (v2.1); Security & Governance Design Document (v1.6); University Feature Overview & ITSM Companion Guide (v1.0)

---

## 1. Frontend Architecture & UI Standards

### UI Component Framework & Layout Architecture

* **Framework Foundation:** Built on Microsoft Fluent UI Blazor (`Microsoft.FluentUI.AspNetCore.Components` and `Microsoft.FluentUI.AspNetCore.Components.Icons`). Pinned to a stable release, favoring the mature v4 line unless v5 achieves comprehensive feature and stability parity for DataGrid, Dialogs, and Calendar/Date pickers at compile time.
* **Thin UI Wrappers:** Core interactive primitives subject to upstream component churn (Dialogs, Toasts/Notifications, DataGrid wrappers, and Filter Bars) must be wrapped inside local application-level components (e.g., `<ApmDialog>`, `<ApmDataGrid>`) to eliminate direct third-party API coupling.
* **Minimal JS Interop Modules:** Restrict custom JavaScript execution to isolated interop modules:
  * `cytoscapeInterop.js`: Manages `<DependencyGraphCanvas/>` lifecycle, Pan/Zoom state, and Dagre hierarchical layout calculations.
  * `layeredFlowInterop.js`: Measures DOM boundaries using `getBoundingClientRect` and dynamically recalculates cubic Bezier SVG paths across swimlanes via `ResizeObserver`.
  * `browserUtils.js`: Houses small utilities for document title updates and tab-focus window events.
  * `operationsUtils.js`: Creates browser-side CSV downloads from data already authorized and returned by the API (U-17).

### Data Synchronization & Networking Protocol

* **Stateless HTTP Polling Architecture:** Eliminates long-lived WebSocket or SignalR connections to minimize state synchronization overhead on load-balanced campus infrastructure.
* **Polling Cadence:** Global dashboards and service health monitors automatically synchronize via lightweight REST calls (`GET /api/status/summary`) every 30 to 60 seconds (configurable per deployment).
* **Tab Visibility Re-Sync:** Implements the Page Visibility API via JS Interop to pause timers during background operation and trigger an immediate data fetch when the browser tab regains user focus.

### Accessibility, Terminology & Security Baselines

* **WCAG 2.1 Level AA Compliance (U-06):** Applies universally across both the interactive Blazor WebAssembly portal and the static CDN public status page. Health and risk states must never depend on color alone; every state indicator must pair distinct foreground icons (e.g., checkmark, warning triangle, octagon) with accessible ARIA text labels and minimum 4.5:1 contrast ratios.
* **Dynamic Label Taxonomy Overrides (`ui_label_overrides` / S-04):** Core concepts (`Component`, `BusinessApplication`, `BusinessService`, `BusinessCapability`) must render labels resolved at runtime from the active campus taxonomy preset (e.g., switching between CAUDIT, Higher Education Reference Model (HERM), and standard enterprise naming).
* **Authentication Boundary & Access Control:** All interactive Blazor WASM routes require Microsoft Entra ID authentication via OpenID Connect (OIDC) / Microsoft Authentication Library (MSAL) using Authorization Code Flow with PKCE. The single unauthenticated surface is the static CDN-hosted Public Status Page, restricted strictly to `VisibilityTier.Public` nodes operating in `EnvironmentType.Prod`.

---

## 2. Role-Based Views & Screen Inventory

| Route / View | Primary Personas | Purpose & Key UI Elements | Related Req IDs |
| :--- | :--- | :--- | :--- |
| **Public Status Page** *(External Static CDN)* | Jordan (Student), Public | Zero-login, mobile-first static HTML/JSON view loading in <2s on cellular connections. Uses plain-English service labels (`public_display_name`), WCAG 2.1 AA status badges, and displays only Public + Prod nodes. | F-08, U-03, U-04, U-06, P-03, INT-01 |
| **My Services Dashboard** (`/` Landing; current development route `/operations`) | Priya, David, Linda | Personalized view of owned applications and capabilities, live upstream outages, scheduled maintenance banners, alert mute toggles, and direct links to pending governance attestations. | U-10, U-13, U-14, P-02 |
| **Service Desk Triage View** (`/triage`) | Samira, Devon | Single-screen searchable table across Layers 1–3 showing Direct vs. Effective status (derived from `node_statuses`), root-cause links, owner contacts, `ticket_category_queue`, `support_tier`, searchable aliases, and Knowledgebase links. | U-05, F-04, P-02 |
| **Quick Register Form** (`/nodes/quick-register`) | Priya (`FederatedPartner`) | Low-friction <2-minute form limited to 5–6 essential fields. Supports `?upstreamNodeId={nodeId}` pre-selection from outage notification emails (U-24), a sanitized vendor picker (`id`, `name` only), and dynamic field hiding for non-software assets. | U-02, U-24, F-02, SEC-03 |
| **Node Detail & Adaptive Profile Tabs** (`/nodes/{id}`) | Marcus, Liam, Hannah, Priya, Elena | Progressive-disclosure tabs separating essential fields from 1:1 profile details (`application_profiles`, `integration_profiles`, `component_profiles`), governance/COBIT/CAUDIT tags, dynamic `<DynamicFieldRenderer/>` custom fields (`custom_field_definitions`), and optional `monitoring_url` link. | F-01, F-10, F-11, S-05 |
| **Application Catalogue & Integrations Views** (`/catalogue`, `/integrations`) | Greg, Elena, Liam, Hannah | Filtered tabular views for `UserApplication` (TIME target state, vendor/contract, security posture, routing queue) and `AutomatedProcess` (interface type, direction, frequency, volume, data format, SLA window). | U-18, F-01 |
| **Layered Flow Explorer** *(Default Tab)* | Priya, Marcus, Tanya, Nadia, Hannah | Focused ego-graph with 6 horizontal CSS Flexbox swimlanes (top-to-bottom: `BusinessCapability`, `BusinessService`, `UserApplication`, `AutomatedProcess`/`ManualProcess`, **Layer 1B: Hosted Services**, **Layer 1A: Compute / OS Hosts**). Renders SVG cubic Bezier overlay (Hard/HostedOn solid, Soft dashed), lane cap of 6–8 visible cards (prioritizing degraded/Tier-1) with `+ N more` overflow chip, and hover dimming. | U-20, R-05 |
| **Graph Map View** *(Cytoscape.js Tab)* | Marcus, Greg, Samira, Elena | Full pan/zoom/Dagre interactive campus-wide dependency canvas with live blast-radius propagation overlays and node grouping filters. | U-07, P-01 |
| **Server Impact & Contact Popup** | Marcus, Greg, Samira | In-context overlay opened by clicking any Layer 1 node: displays impacted components, dependent apps/services/capabilities, consolidated technical & business owner directory, one-click pre-populated email (U-09), and configurable CSV export with optional contact columns (U-17). | U-08, U-09, U-17 |
| **Outage Management & Calendar View** (`/outages`, `/outages/calendar`) | Marcus, Greg, Tanya, Linda, Priya, David | Rapid <30s outage logging (U-01), Planned/Unplanned & Minor/Major badges, 3×3 Severity × Frequency degradation matrix picker, timeline updates, maintenance conflict preview (U-12), and scannable calendar view (U-11). | F-06, U-01, U-11, U-12, U-14 |
| **Owner Health Check Verification** (`/outages/{outageId}/health-check/{requestId}`) | `IncidentAdmin`, Tech/Business Owners | Entra ID SSO-gated verification screen showing only nodes the logged-in user is authorized to verify; **Pass** / **Fail** selector, comments box, and **Add Missed Affected System** link (U-24). | U-21, U-24, SEC-01 |
| **Governance & COBIT Risk Dashboard** (`/governance`) | Elena, Catherine, Greg, Nadia | Aggregated institutional health, COBIT/CAUDIT coverage, single-point-of-failure flags (e.g., Tier-1 without secondary owner or non-SSO Shadow IT), and dynamic custom-field audit summaries. | U-15, F-09, F-10, S-05 |
| **Governance Attestation View** (`/attestations/{campaignId}`) | `GovernanceAdmin`, Node Owners | Entra ID SSO-gated review list of owned nodes showing `last_verified_at`; quick actions: **Still Accurate & Healthy** (`ConfirmedAccurate`), **Needs Update**, or **Recommend Retire** with optional comments. | U-23, S-01 |
| **Federated Partner Bulk Import Wizard** (`/admin/import`) | `SystemAdmin`, `GovernanceAdmin`, `FederatedPartner` | JSON/CSV upload wizard to bulk-import baseline Layer 1 and Layer 2 nodes, validate DAG/cycles, create `dependency_edges`, and auto-grant default `Reference` permissions. | U-22 |

### Task 8 Development Implementation

Inventory browsing is at `/inventory`, registration at `/inventory/new`, and
vendor and taxonomy administration at `/administration/inventory`. Details
are progressively disclosed at `/inventory/{id}`. The authorized inventory
list supports search, filters, sorting and client-side pagination; Reference
access does not expose contextual metadata. Confirmations guard retirement,
dependency removal and visibility changes, and navigation warns about unsaved
drafts. The earlier `/inventory?upstreamNodeId=` registration links remain
supported. Automated accessibility checks do not replace manual review or
representative-persona testing.

The development-only operational workspace is available at `/operations`,
`/service-desk`, and `/triage`. `/triage` is now the API-backed service-desk
view; the earlier fictional demo triage remains available at `/demo-triage`.
The root route remains the local development demo and does not yet provide
production identity or an institutional dashboard.
The workspace includes owned-service and health-check summaries, searchable
visible inventory, catalogue and integration sections, a scheduled/active
maintenance calendar, outage impact details, opt-in authorized owner-email
columns for impact CSV export, per-outage notification mute controls, and a
focused dependency diagram for the selected service. The API projection
includes contact, alias, routing, and direct-status details only when the
caller has Read access; Reference-only results retain the existing sanitized
name, kind, and effective status.
Service-desk details show authorized related-incident updates and distinguish
recorded impact snapshots from current status. Directly affected records are
not presented as confirmed root causes. Authorized incident-management and
service-desk staff can load health-check responses; access is rechecked on
refresh, and stale responses are labeled.
The focused diagram groups direct visible dependencies into six business,
application/process, hosted-service, and compute/OS lanes, plus an
unclassified technology group when needed. Technology classification is
explicitly entered on the component profile; missing or inaccessible
classification is not inferred. It limits each lane to six records until
expanded, prioritizes degraded or Tier-1 nodes, and provides a text
alternative. Relationship labels distinguish HostedOn, configured severity,
approval and status propagation; proposed and flagged lines have distinct
patterns. Hovering a diagram node dims unrelated visible nodes and edges;
the text alternative remains available without hover. Dependency-list requests require Read access to
the selected node and exclude endpoints the caller cannot see. A Network /
Request table shows recorded direction, protocol and port only when both
endpoints are readable; encryption is not currently recorded. Relationship
editing is unavailable when either endpoint is Reference-only, so hidden
metadata cannot be overwritten from an incomplete form.
Operational refresh runs every 30 seconds while visible and resynchronizes
when the browser tab becomes visible.

The shared responsive shell provides primary navigation, a skip link, and a
development-only impersonation warning. Its dark navigation takes visual
direction from the supplied example; the full dark theme and additional
layered-explorer interactions remain future work, subject to the checks in the
technical specifications. Dedicated `/catalogue` and
`/integrations` views list visible records, support name/status/authorized
alias search, effective-status filtering, name/status sorting, and display
permitted profiles on selection. Their tables show authorized application
and integration profile fields, with target-state, vendor, WAF and
internet-facing filters for applications and interface-type and direction
filters for integrations. Profile filters exclude Reference-only records.
Reference-only directory results contain only the authorized node stub. They
refresh every 30 seconds while visible and on visibility restoration.
Readable application details include the vendor, assessment, recovery and
support fields; integration details include the assessment score.

The dedicated `/outages/calendar` view shows authorized events in a monthly
grid and chronological list, with local time-zone information and visible-tab
refresh. Events without an end are displayed only on their start date; no
academic-calendar conflict source is connected.

Owner health checks link to Quick Register with a server-authorized upstream
suggestion and a fixed return link. The server revalidates the proposed
dependency on registration. A new record is not directly added to the outage,
and its proposed dependency does not propagate status until approved.
Dashboard links open an individual pending health check only when its outage
and request IDs match an authorized request returned by the server. Development
sign-in requires returning to the link; production Entra sign-in remains
task 9.

The `/dependencies` view provides an authorized Cytoscape/Dagre map, a
synchronized keyboard-accessible node and relationship table, dependency and
network/request lenses, search, filters, fit, zoom, and selection. Its
snapshot is explicitly partial when it exceeds 500 visible nodes or 2,000
visible relationships. Separate paginated modes browse all visible nodes
(including isolated nodes) or visible relationships with both endpoints;
relationship pages retain edges across node-page boundaries. Pages contain at
most 150 nodes or 75 relationships and are independently authorized snapshots,
so changes between page loads can affect results. Filters apply to the current
page only. Only edges with two visible endpoints and at least one readable
endpoint are included; network metadata requires Read access to both.
The diagram falls back to tables if it exceeds 150 nodes or 400 relationships
or if the graph library cannot load. The map refreshes while visible and on
visibility restoration.

This is a development baseline, not completion of every target in the screen
inventory above. An unbounded single-view campus-wide map, remaining
layered-flow interactions, and governance-attestation links remain
unimplemented. The browser smoke workflow passed against an isolated fresh
API/Web host with a disposable fictional database. It covers the operational
route, automated accessibility scan, mobile reflow, demo-triage preservation,
API error recovery, visibility resynchronization, 30-second polling, CSV
initiation, directory access restrictions, and mobile navigation focus.
Manual accessibility review remains necessary.

---

## 3. Multi-Lens Graph Toggle & Edge Validation Rules

### Analytical Graph Lenses (U-20)

The graph engine provides two distinct analytical projections across the same topological dataset:

* **Dependency View (Blast-Radius Analysis):**
  * Focuses on provider-to-consumer operational dependency.
  * **Hard Edge:** Rendered as a solid stroke. Outages on provider nodes cascade fully to consumer nodes, setting their Effective Status to match the provider severity.
  * **Soft Edge:** Rendered as a dashed stroke. Outages on upstream providers cascade partially, capping consumer degradation at `Degraded` to indicate redundant architecture or fallback capacity.
  * **HostedOn Edge:** The hosting node is the provider and the hosted node the consumer for status propagation. The layered view may render the placement relationship from the hosted-service lane toward its compute-host lane; visualization direction does not change graph semantics. Carries full Hard propagation characteristics.
* **Network / Request View (Traffic & Port Flow):**
  * Focuses on active runtime communication and data flow (caller-to-callee orientation).
  * Edge labels display protocol, destination port, and encryption requirements (e.g., `HTTPS :443`, `SFTP :22`, `SMB :445`, `PostgreSQL :5432`).
  * Edges without explicitly mapped ports render a generic directional indicator based on data movement metadata.

### Directed Acyclic Graph (DAG) Validation & Prevention of Cycles

* **Duplicate Edge Prevention:** The UI enforces strict DAG constraints. If an operator attempts to define an edge between two nodes where a relationship already exists, the interface intercepts the action with a validation warning modal.
* **Dependency Editing:** Authorized writers may edit a relationship's provider, severity, type, request direction, notes, and network details. A stale edit is rejected; a changed relationship returns to Proposed and must be approved again before propagating status.
* **Bidirectional Constraint Guidance:** Bidirectional operational dependencies are prohibited in the core engine. The dialog informs the user: *"Direct cyclic dependencies are prohibited by the graph topology engine. If system A and system B exchange bilateral data, each interface direction must be modeled as a distinct AutomatedProcess integration node."*

---

## 4. Adaptive Forms, Field-Level Sanitization & Feature Locks

### Adaptive Dynamic Layouts

Forms adapt dynamically to the `node_kind` attribute to eliminate administrative cognitive load:

* **Suppressed Technical Attributes:** For `ManualProcess`, `BusinessService`, and `BusinessCapability` node kinds, the UI suppresses infrastructure attributes including `hosting_type`, `auth_method`, `code_repo_url`, and `service_url`.
* **Profile Attachment:** Specific technical detail sections mount only when appropriate: `application_profiles` render exclusively for software applications, `integration_profiles` for integration pipelines, and `component_profiles` for infrastructure components.

### Reference-Level Data Sanitization (SEC-03)

To safeguard sensitive infrastructure details while supporting federated self-service registration:

* Users granted only `Reference` role permissions see sanitized node stubs within autocomplete pickers and relationship selectors:
  * **Visible Fields:** `id`, `name`, `node_kind`, and current `effective_status`.
  * **Sanitized Fields:** Hostnames, fully qualified domain names (FQDNs), IP addresses, CIDR blocks, maintenance windows, vulnerability/security flags (MFA/WAF/PQC posture), contract costs, and internal operational notes are completely excluded from client payloads.

### External Ticketing Hand-Off ("Report Suspected Issue")

When an operator views an upstream dependency owned by another division, an external issue button renders based on institutional configuration:

* `TicketingHandOff:Mode == "ExternalUrl"`: Launches an external browser tab to the ITSM portal pre-populated with target service tags and caller context.
* `TicketingHandOff:Mode == "Mailto"`: Opens the default desktop mail client with pre-filled subject, body template, and designated team routing queues.
* `TicketingHandOff:Mode == "Disabled"`: Hides the hand-off button completely.

### API-Managed Mode & Modular Feature Locks

* **API-Managed Mode (`Inventory:Mode == "ApiManaged"`):**
  * Disables all interactive manual create, update, and delete actions across nodes.
  * When `LockEdgesInApiManagedMode == true`, manual edge authoring and deletion tools are locked.
  * Form fields display a prominent warning banner: *"This node is synchronized from an external authoritative source of truth. Direct mutations are disabled in the web console."*
* **Targeted Feature Locks:** Independent configuration keys allow selective disabling of sub-systems without taking the whole application offline:
  * `LockOutagePlanningUi`: Locks planned outage entry and calendar adjustments into read-only mode.
  * `LockIncidentManagementUi`: Locks active incident declarations and severity adjustments.
  * `LockStatusPagesUi`: Freezes public status modifications and broadcast message updates.
  * `LockCommunicationsUi`: Restricts manual notification dispatching and subscriber list mutations.

---

## 5. Error & Empty States

### Structured HTTP Error Handling (ProblemDetails)

The Blazor client parses RFC 7807 `ProblemDetails` payloads returned by the API to present context-aware remediation instructions:

* **400 Bad Request:** Field-level validation summaries rendered directly adjacent to input fields.
* **401 Unauthorized / 403 Forbidden:** Inline alert card displaying: *"Your current role does not possess permissions to modify this node. Contact the designated node owner or an Application Administrator."*
* **409 Conflict:** Specific warnings detailing graph cycle violations or `DeleteBehavior.Restrict` blocks (e.g., *"Cannot remove this node because 4 dependent services rely on it as a critical upstream provider."*).

### Unhandled System Failures (500 Internal Server Error)

* **Standard User View:** Displays a non-technical error boundary card: *"An unexpected system error occurred while processing this request."* Accompanied by a one-click copyable `traceId` for OpenTelemetry log tracing.
* **Privileged User View:** If the environment is `Development` or the authenticated user holds the `SystemAdmin` role, an expandable drawer reveals exception class names, stack traces, and SQL/EF Core failure snippets.

### SystemAdmin Safe Cleanup Tooling

* In governance and audit administration screens, physical hard deletion is strictly prohibited on production records with existing operational history.
* The UI displays a destructive **Hard Delete Record** button exclusively to authenticated `SystemAdmin` users, and only when the selected record is soft-deleted and maintains zero active, downstream, or historical graph connections.