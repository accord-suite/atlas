# Security & Governance Design Document: Accord

**Project:** Open-Source Federated Application Portfolio Management (APM), Blast-Radius Alerting & Dependency-Driven Status Platform for Academic Institutions\
**Version:** 1.6 (Draft)\
**Companion Documents:** User Personas (14 Personas); IT Investment Proposal; Functional Requirements Document (FURPS+ v3.0); Data Model Design Document (v2.3); Development & Container Architecture Design Document (v1.2); Technical Specifications Document (v2.1)

---

## 1. Security Architecture Overview

**Accord** separates **Authentication & Privileged App Roles** (handled externally via Microsoft Entra ID SSO and JWT `roles` claims) from fine-grained **Node Authorization** (managed entirely inside PostgreSQL).

* **SSO Authentication Only (Entra ID / OIDC):** Zero passwords stored; zero-login magic/HMAC links prohibited for interactive actions.
* **Deny-by-Default Node Access:** Default `visibility_tier = Restricted (0)`. Access requires explicit group grant, privileged role, or `Internal`/`Public` tier.
* **4-Level Cumulative Node RBAC (`nodes <-> groups <-> people`):** `Reference (1)` → `Read (2)` → `Write (3)` → `Owner (4)`.
* **Entra ID Privileged App Roles:** `SystemAdmin`, `IncidentAdmin`, `GovernanceAdmin`, `ServiceDesk`, and machine role `api.node.write`.
* **Strict Public/Internal Isolation:** Public CDN exports read only sanitized projections of `Public` + `Prod` nodes.

---

## 2. Visibility Tiers (SEC-03)

| Visibility Tier | Enum | Who Can Read? | Typical Use Cases |
| :--- | :--- | :--- | :--- |
| **Restricted** *(Default)* | `0` | Explicit group grant or privileged role. `Reference` grants expose only sanitized stubs (`id`, `name`, `node_kind`, `effective_status`). | Layer 1 servers, firewalls, IP/subnets, sensitive research apps, non-prod. |
| **Internal** | `1` | Any authenticated campus user (implicit Read). | Shared Central IT nodes, internal status pages, Application Catalogue. |
| **Public** | `2` | No login required. Eligible for static CDN export when `environment = Prod`. | Student/public-facing Business Services (Wi-Fi, LMS, Registration). |

---

## 3. Node-Level RBAC & Effective Permission Resolution

* **`Reference (1)`:** Dependency picker stub only (`id`, `name`, `node_kind`, `effective_status`), maintenance visibility, External Ticketing Hand-Off. Hides FQDNs, IPs, patch windows, security flags, vendor contracts, and internal notes.
* **`Read (2)`:** All `Reference` rights plus full node details, profiles, dependencies, owners, and outage history.
* **`Write (3)`:** All `Read` rights plus edit node attributes, 1:1 profiles, dependency edges, `direct_status`, and `node_owners`.
* **`Owner (4)`:** All `Write` rights plus soft-deleting (`deleted_at`), changing `visibility_tier`, and managing `node_group_permissions`.

**Org-Unit-Scoped `FederatedPartner` Creation:** Gated to `SystemAdmin` or groups with `groups.can_create_nodes = true` (bound to an `org_unit_id`). Can create Layer 2 and departmental Layer 1 nodes (never Layer 3 `BusinessCapability`), auto-assigning `Owner (4)` to the creator's group.

---

## 4. Institutional IAM (midPoint) & Governance Controls

* **Provisioning API:** `/api/iam/users`, `/api/iam/groups`, `/api/iam/groups/{id}/members` secured via Entra ID client-credentials so midPoint/Grouper can reconcile memberships using `external_subject_id` and `external_source_key`.
* **Environment Guardrail (F-12):** Only `environment = Prod` + `visibility_tier = Public` export to CDN.
* **API-Managed Mode (INT-05 / SEC-05):** When `InventoryMode == "ApiManaged"`, all human UI node/edge mutations are locked; only Entra ID tokens with `api.node.write` can mutate inventory via REST.
* **Health Check Verification Auth (U-21):** Authorized for `SystemAdmin`, `IncidentAdmin`, registered `node_owners`, or `Write`/`Owner` group members via Entra ID SSO.
* **Health Check Response Read:** Active mapped `SystemAdmin`, `IncidentAdmin`, and `ServiceDesk` users may read responses when they have Read access to the outage's direct components and each returned request's node. This does not grant permission to create requests or submit responses. The current development persona authentication is not production Entra authentication.