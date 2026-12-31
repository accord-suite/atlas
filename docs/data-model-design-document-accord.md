# Data Model Design Document: Accord

**Project:** Open-Source Federated Application Portfolio Management (APM), Blast-Radius Alerting & Dependency-Driven Status Platform for Academic Institutions\
**Version:** 2.3 (Draft)\
**Target Stack:** .NET WebAPI, Entity Framework Core (Npgsql), PostgreSQL 16+\
**Companion Documents:** Technical Specifications Document (v2.1); Security & Governance Design Document (v1.6); User Personas — Accord; IT Investment Proposal — Accord; Functional Requirements Document (FURPS+ v3.0); Development & Container Architecture Design Document (v1.0)

---

## 1. Architectural Principles & Design Decisions

This data model translates the 65 FURPS+ requirements into a single, container-friendly PostgreSQL relational schema—eliminating the need for a separate graph database (such as Neo4j) while still delivering sub-200ms multi-hop blast-radius traversal and flexible governance schemas.

Key design decisions:

* **Single Unified Graph Table with Explicit Architecture Layers (`nodes` + `dependency_edges`):** Every node possesses an explicit `architecture_layer` (`1 = Technology`, `2 = ApplicationProcess`, `3 = Business`) paired with a fixed `node_kind` (`TechComponent`, `UserApplication`, `AutomatedProcess`, `ManualProcess`, `BusinessService`, `BusinessCapability`). Directed edges in `dependency_edges` enforce the metamodel guardrail `source.architecture_layer <= target.architecture_layer`.
* **Hybrid Metadata Model (Strongly-Typed Profiles + GIN-Indexed Custom Attributes):** Core operational/graph fields and dedicated 1:1 profile tables (`application_profiles`, `integration_profiles`, `component_profiles`, and `vendors`) remain strictly typed in EF Core. Evolving institution-specific compliance fields are supported via `custom_field_definitions` and a GIN-indexed `custom_attributes` (`jsonb`) column on `nodes`.
* **Materialized `effective_status` with Event-Driven Recomputation:** Live operational health is stored in the event-driven `node_statuses` table (`status`, `status_source`, `effective_from`, `effective_to`), where active rows (`effective_to IS NULL`) represent each node's current state without race conditions.
* **Cycle-Safe DAG Enforcement:** Both application-layer validation on edge creation and `ARRAY` path tracking inside recursive CTEs prevent infinite loops.
* **Strict Three-Tier Visibility & Security Isolation:** Visibility (`0 = Restricted`, `1 = Internal`, `2 = Public`) is enforced at the entity level via EF Core global query filters and explicit DTO projections.
* **UUIDv7 Primary Keys:** All entities use time-ordered `uuid` primary keys generated client-side via `Guid.CreateVersion7()` in .NET 10 LTS and configured with `ValueGeneratedNever()` in EF Core.
* **Soft Deletes Only (`deleted_at`) & `DeleteBehavior.Restrict`:** Core entities use nullable `deleted_at` (`timestamptz?`) as the soft-delete state marker; `deleted_by_user_id` (`uuid?`), where stored, is audit attribution only. Ordinary lists, searches, and relationship selectors exclude deleted records. Authorized direct-by-ID detail views may include them and must visibly identify the record as deleted, including its timestamp. All EF Core foreign keys use `DeleteBehavior.Restrict`.

---

## 2. Logical Domain Map (5 Bounded Areas)

1. **Taxonomy, Dropdown Presets, UI Labels & Custom Fields:** `taxonomy_presets`, `lookup_options`, `node_framework_tags`, `ui_label_overrides`, `custom_field_definitions`
2. **Federated Dependency Graph & 1:1 Profiles:** `nodes`, `dependency_edges`, `vendors`, `application_profiles`, `integration_profiles`, `component_profiles`
3. **Org Units, People, Groups & In-App Node RBAC:** `org_units`, `users`, `groups`, `group_members`, `node_group_permissions`, `node_owners`
4. **Outages, Updates, Health Checks, Attestation, Calendar & M365 Teams Sync:** `outages`, `outage_components`, `outage_updates`, `outage_impact_snapshots`, `outage_mutes`, `outage_health_check_requests`, `outage_health_check_responses`, `attestation_campaigns`, `attestation_responses`
5. **Worker Control Queue, Notifications & Integrations:** `dispatch_control_records`, `node_notification_subscriptions`, `notification_logs`, `cdn_publish_jobs`, `webhook_endpoints` (publication and integrations remain deferred)

---

## 3. Core PostgreSQL Schema & EF Core Entity Definitions

> **Soft Delete & Filtered Unique Indexes Note:** Core entities (`users`, `groups`, `vendors`, `outages`, `custom_field_definitions`) inherit `deleted_at` (`timestamptz?`) and `deleted_by_user_id` (`uuid?`) via a shared `SoftDeletableEntity` base class. `deleted_at` alone determines soft-delete state; `deleted_by_user_id` is audit attribution. Normal selection queries exclude deleted rows, while authorized direct detail lookup may include and display them. All unique constraints across soft-deletable entities use PostgreSQL filtered unique indexes (`WHERE deleted_at IS NULL`).

### 3.1 Taxonomy, Dropdown Presets & UI Labels (F-10, F-11, S-04)

#### `taxonomy_presets`

| Column | PostgreSQL Type | EF Core Type | Constraints / Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | `Guid` | PK |
| `code` | `varchar(50)` | `string` | Unique (e.g., `COBIT_2019`, `CAUDIT_HERM`, `CUSTOM_ORG`) |
| `name` | `varchar(150)` | `string` | Display name |
| `version` | `varchar(30)` | `string` | Schema version (e.g., `2019`, `3.1`) |
| `is_built_in` | `boolean` | `bool` | True for seeded COBIT/CAUDIT defaults |
| `is_active` | `boolean` | `bool` | Partial unique index ensuring one active schema per deployment |
| `created_at` | `timestamptz` | `DateTimeOffset` | Audit timestamp |

#### `lookup_options`

| Column | PostgreSQL Type | EF Core Type | Constraints / Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | `Guid` | PK |
| `taxonomy_preset_id` | `uuid` | `Guid` | FK → `taxonomy_presets.id` |
| `option_group` | `smallint` | `OptionGroup` | `1 = BusinessCapabilityCatalog`, `2 = FrameworkTerm`, `3 = ComponentCategory` |
| `code` | `varchar(60)` | `string` | Unique per preset + `option_group` (e.g., `DSS04`, `INFRA_SERVER`) |
| `domain` | `varchar(100)` | `string?` | Optional domain grouping |
| `display_name` | `varchar(200)` | `string` | Standardized title / UI dropdown label |
| `description` | `text` | `string?` | Guidance text or definition |
| `sort_order` | `integer` | `int` | Display ordering in dropdowns |
| `is_active` | `boolean` | `bool` | Controls active status in UI dropdown lists |

#### `component_options`

Independent of taxonomy presets, these system-admin-managed choices have
`id`, `group`, `name`, optional `behavior`, `sort_order` and `is_active`.
Groups cover kind, environment, component type, management, solution type,
lifecycle and fit. Kind, environment and lifecycle options retain their
underlying system behavior when renamed; disabled options remain readable on
existing records. Criticality is not configured in this table.

#### `node_framework_tags`

Composite PK `(node_id, lookup_option_id)` with FKs to `nodes.id` and `lookup_options.id`.

#### `ui_label_overrides` (S-04)

| Column | PostgreSQL Type | EF Core Type | Constraints / Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | `Guid` | PK |
| `taxonomy_preset_id` | `uuid` | `Guid` | FK → `taxonomy_presets.id` |
| `entity_key` | `varchar(60)` | `string` | e.g., `Component`, `BusinessApplication`, `BusinessService`, `BusinessCapability` |
| `singular_label` | `varchar(100)` | `string` | Custom UI singular label override |
| `plural_label` | `varchar(100)` | `string` | Custom UI plural label override |

#### `custom_field_definitions` (S-05)

| Column | PostgreSQL Type | EF Core Type | Constraints / Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | `Guid` | PK |
| `target_node_kind` | `smallint` | `NodeKind` | Target node kind this field applies to |
| `key` | `varchar(60)` | `string` | Attribute key, unique per `target_node_kind` (e.g., `pqc_ready`) |
| `label` | `varchar(120)` | `string` | UI display label |
| `data_type` | `smallint` | `CustomFieldDataType` | `1 = Bool`, `2 = Text`, `3 = Select`, `4 = Date`, `5 = Number` |
| `options_json` | `jsonb` | `string?` | Permitted options array when `data_type` is `Select` |
| `section_group` | `varchar(60)` | `string` | UI grouping (e.g., `Security`, `Governance`) |
| `is_required` | `boolean` | `bool` | Validation enforcement in forms |
| `is_active` | `boolean` | `bool` | Active status toggle |

### 3.2 Federated Nodes, 1:1 Profiles & Dependency Graph

#### `nodes`

| Column | PostgreSQL Type | EF Core Type | Constraints / Notes |
| :--- | :--- | :--- | :--- |
| `id` | `uuid` | `Guid` | PK (UUIDv7) |
| `architecture_layer` | `smallint` | `ArchitectureLayer` | `1 = Technology`, `2 = ApplicationProcess`, `3 = Business` |
| `node_kind` | `smallint` | `NodeKind` | `1 = TechComponent`, `2 = UserApplication`, `3 = AutomatedProcess`, `4 = ManualProcess`, `5 = BusinessService`, `6 = BusinessCapability` |
| `environment` | `smallint` | `EnvironmentType` | `1 = Prod`, `2 = Staging`, `3 = Test`, `4 = Dev` |
| `lifecycle_stage` | `smallint` | `LifecycleStage` | `0 = Proposed`, `1 = Active`, `2 = Retiring`, `3 = Retired` |
| `component_type_id`, `management_id`, `solution_type_id`, `lifecycle_option_id`, `fit_id` | `uuid` | `Guid?` | FKs → `component_options.id`; optional for pre-existing records |
| `environment_name` | `varchar(50)` | `string?` | Specific environment instance label |
| `technical_contact` | `varchar(256)` | `string?` | Email address or team alias; does not grant access |
| `org_unit_id` | `uuid` | `Guid` | FK → `org_units.id` |
| `name` | `varchar(200)` | `string` | Unique across non-deleted components, ignoring case and surrounding spaces |
| `public_display_name` | `varchar(200)` | `string?` | Plain-English label for Business Owners & Public CDN status page |
| `description` | `text` | `string?` | Summary |
| `criticality_tier` | `smallint` | `CriticalityTier` | `1 = Tier1_MissionCritical` through `4 = Tier4_Low` |
| `visibility_tier` | `smallint` | `VisibilityTier` | `0 = Restricted`, `1 = Internal`, `2 = Public` |
| `data_classification` | `smallint` | `DataClassification?` | `0 = Public`, `1 = Internal`, `2 = Confidential`, `3 = Restricted` |
| `auth_method` | `varchar(60)` | `string?` | e.g., `EntraId_OIDC`, `SAML`, `LocalAuth`, `None` |
| `hosting_type` | `varchar(200)` | `string?` | Hosting classification or summary |
| `service_url` | `varchar(300)` | `string?` | Primary live service endpoint / UI link |
| `documentation_url` | `varchar(300)` | `string?` | Confluence, Wiki, or architectural documentation link |
| `knowledgebase_url` | `varchar(300)` | `string?` | Service Desk / user-facing KB link |
| `code_repo_url` | `varchar(300)` | `string?` | Git repository / source URL |
| `custom_attributes` | `jsonb` | `JsonDocument` | GIN-indexed dynamic institutional key-values |
| `last_verified_at` | `timestamptz` | `DateTimeOffset?` | Supports periodic data hygiene prompts (S-01) |
| `created_at / updated_at` | `timestamptz` | `DateTimeOffset` | Audit timestamps |
| `deleted_at` | `timestamptz?` | `DateTimeOffset?` | Soft-delete timestamp; null = active |
| `deleted_by_user_id` | `uuid?` | `Guid?` | FK → `users.id` |
| `row_version` | `xid` (system col) | `uint` | EF Core optimistic concurrency token |

#### `vendors`

`id` (PK UUIDv7), `name` (`varchar(150)` Unique), `contact_name` (`varchar(150)?`), `contact_email` (`varchar(256)?`), `notes` (`text?`). FederatedPartner users receive only `id` and `name`.

#### `application_profiles` (1:1 for `UserApplication`)

`node_id` (PK/FK), `vendor_id` (FK?), `has_support_contract` (`bool`), `deployment_method`, `target_state` (TIME), `assessment_score` (`numeric(5,2)`), `technical_fit`, `standards_status`, `is_centrally_managed` (`bool`), `waf_enabled` (`bool?`), `internet_facing` (`bool?`), `data_residency`, `rto`, `rpo`, `ticket_category_queue`, `support_tier`, `aliases`.
The legacy application-only technical-fit text and centrally-managed flag are
retained separately from the cross-kind component choices.

#### `integration_profiles` (1:1 for `AutomatedProcess`)

`node_id` (PK/FK), `interface_type`, `direction`, `frequency`, `volume`, `data_format`, `assessment_score` (`numeric(5,2)`), `sla_window`.

#### `component_profiles` (1:1 for `TechComponent`)

`node_id` (PK/FK), `hostname_or_fqdn`, `ip_or_subnet`, `os_platform`, `hosting_location`, `patch_window`, `monitoring_url`.

#### `dependency_edges`

`source_node_id` is the provider and `target_node_id` the consumer.
`id` (PK), `source_node_id` (FK, indexed), `target_node_id` (FK,
indexed), `edge_severity` (`1 = Hard`, `2 = Soft`), `approval_status`
(`0 = ProposedByDept`, `1 = Approved`, `2 = FlaggedForReview`), `notes`,
`created_by_user_id`, `created_at`, `relationship_type` (`1 = DependsOn`;
historical ended records may retain `2 = HostedOn`), `request_direction` (`0 = None`, `1 = SourceToTarget`,
`2 = TargetToSource`, `3 = Bidirectional`), `network_protocol`,
`network_port`, `ended_at`, and `ended_by_user_id`. Edge updates use PostgreSQL's
`xmin` system column as a row version; it is not an application-managed table
column.

Only active (`ended_at IS NULL`) edges can be traversed. Proposed and flagged
edges are retained and participate in DAG-cycle prevention, but only Approved
edges propagate status. Removing an edge records its end time and actor rather
than deleting its history. The application serializes graph and retirement
mutations with the inventory transaction advisory lock before checking for
cycles, duplicate active edges, or active dependencies. Editing an edge checks
the row version and returns changed definitions to Proposed, requiring
reapproval before they propagate status.

#### `node_statuses`

| Column | PostgreSQL Type | Notes |
| :--- | :--- | :--- |
| `id` | `uuid` | PK |
| `node_id` | `uuid` | FK → `nodes.id` |
| `status` | `smallint` | `0 = Healthy`, `1 = Degraded`, `2 = Outage` |
| `status_source` | `varchar(40)` | Source category; `Effective` identifies computed rows |
| `source_id` | `uuid` | Stable source identity; legacy manual status uses the zero UUID |
| `is_effective` | `boolean` | Distinguishes source rows from computed effective history |
| `effective_from / effective_to` | `timestamptz` | Half-open period; null `effective_to` is current |

Each node may have multiple concurrent direct source rows, uniquely identified
by `(node_id, status_source, source_id)`, and at most one active effective row.
Direct status is the highest active source severity; effective status is the
highest status propagated from the node and its reachable approved providers.
Clearing one source leaves other sources active. Recalculation records a new
effective history row only when the computed status changes. `Soft` edges cap
an `Outage` at `Degraded`; `Hard` edges propagate full severity.

### 3.3 Outages, health checks & dispatch intent

#### `outages`

`id` (UUIDv7 PK), `title` (required, 160 characters), `description` (optional,
4000 characters), `outage_type` (`1 = Planned`, `2 = Unplanned`), `severity`
and `frequency` (each `1 = Minor/Rare`, `2 = Moderate/Intermittent`,
`3 = Major/Frequent`), `starts_at`, optional `ends_at`, creator and resolution
actors/timestamps, `deleted_at`, `deleted_by_user_id`, and PostgreSQL `xmin`
for optimistic concurrency. `ends_at`, when supplied, must be later than
`starts_at`. Only an authorized incident administrator may create, edit,
activate, or resolve an outage.

The source documents require a 3-by-3 severity/frequency selection but do not
define its values. The current provisional mapping treats a product below 4 as
`Degraded` and a product of 4 or more as `Outage`; product-owner confirmation
is still required. A future-dated planned outage remains scheduled until due;
the worker then activates it under the configured service-user audit identity.
An incident administrator may also activate it once due. The worker resolves
the outage at its scheduled end; an incident administrator may resolve it
earlier.

#### `outage_components` and `outage_impact_snapshots`

`outage_components` has the composite key `(outage_id, node_id)` and records
the explicitly declared root systems. An impact snapshot has `outage_id`,
`root_node_id`, `impacted_node_id`, propagated `status`, `hop_distance`, and
the "Not Actually Affected" correction actor/time. The unique key
`(outage_id, root_node_id, impacted_node_id)` retains one snapshot for each
root/path result. A correction suppresses that outage's source at the selected
node and below it; concurrent incidents and other status sources remain active.
Readers see only direct systems they can Read and derived systems for which
they have at least Reference access.

#### `outage_updates`, health checks, and `dispatch_control_records`

`outage_updates` stores timestamped incident narrative and actor. One
`outage_health_check_requests` row is allowed per `(outage_id, node_id)`;
requests target only snapshotted affected nodes. `outage_health_check_responses`
stores Pass/Fail, optional comments, response actor/time, and `xmin`; a user
may submit one versioned response per request. `SystemAdmin`, `IncidentAdmin`,
registered node owners, and users with Write/Owner access may verify a node.

`dispatch_control_records` stores a UUID, event type, aggregate ID, JSONB
payload, creation time, processing status, attempt count, retry time, lease
time, completion time, and the last bounded error. The API inserts each
relevant event in the same transaction as its domain change. The worker claims
with PostgreSQL `FOR UPDATE SKIP LOCKED`, requeues leases older than five
minutes, applies capped exponential backoff, and moves exhausted records to a
dead-letter state. A completed record is distinct from an email delivery.

`node_notification_subscriptions` stores per-user outage and health-check email
preferences by node. Node owners receive email by default and can manage their
own preferences; explicit enabled subscriptions also opt in non-owners with
Read access. `users.partner_outage_alerts` additionally enrolls federated
contacts for outages affecting nodes with explicit group Read or higher,
including propagated impact. This delivery flag does not assign a role.
Each timeline event references its own update. A recipient without Read
on every direct component gets a generic alert without incident text;
inventory names are filtered by current access. `outage_mutes` suppresses only the selected user's outage email
for that incident; it does not suppress health-check requests.
`notification_logs` uniquely keys an email outcome by
dispatch record, recipient, and channel, and records attempt count, bounded
error, status, and successful-send time. This deduplicates worker reprocessing;
SMTP delivery remains at-least-once across a process crash after remote
acceptance and before the success log is committed.

The worker also processes due planned starts and ends under the inventory
advisory transaction lock. It records an explicit configured service user in
the audit log rather than attributing automatic transitions to the incident
creator. The SMTP dispatcher uses configuration-only credentials and requires
TLS except for credential-free loopback development sinks such as Mailpit.

---

## 4. Key PostgreSQL Query Pattern (Cycle-Safe Multi-Hop Blast-Radius)

```sql
WITH RECURSIVE blast_radius AS (
    SELECT
        n.id AS node_id,
        n.id AS root_cause_node_id,
        0 AS hop_distance,
        @direct_status::smallint AS propagated_status,
        ARRAY[n.id] AS visited_path
    FROM nodes n
    WHERE n.id = ANY(@impacted_node_ids)
      AND n.deleted_at IS NULL

    UNION ALL

    SELECT
        e.target_node_id AS node_id,
        br.root_cause_node_id,
        br.hop_distance + 1 AS hop_distance,
        CASE
            WHEN e.edge_severity = 2 AND br.propagated_status >= 2 THEN 1::smallint
            ELSE br.propagated_status
        END AS propagated_status,
        br.visited_path || e.target_node_id
    FROM blast_radius br
    JOIN dependency_edges e ON e.source_node_id = br.node_id
    JOIN nodes target_n ON target_n.id = e.target_node_id
    WHERE NOT (e.target_node_id = ANY(br.visited_path))
      AND target_n.deleted_at IS NULL
      AND e.ended_at IS NULL
      AND e.approval_status = 1
)
SELECT
    br.node_id,
    n.name,
    n.public_display_name,
    n.architecture_layer,
    n.node_kind,
    n.criticality_tier,
    MIN(br.hop_distance) AS min_hop_distance,
    MAX(br.propagated_status) AS worst_propagated_status
FROM blast_radius br
JOIN nodes n ON n.id = br.node_id
WHERE n.deleted_at IS NULL
GROUP BY br.node_id, n.name, n.public_display_name, n.architecture_layer, n.node_kind, n.criticality_tier;
```