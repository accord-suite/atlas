# Accord: University Feature Overview & ITSM Companion Guide

**Version:** 1.0\
**Audience:** Higher-Education CIOs, IT Directors, Enterprise Architects, Governance Leads, and Service Desk Leaders\
**Licensing & Stewardship:** Open-Source, Zero-License-Fee Container Stack — *Human-Led, Human-Owned, AI-Augmented*

---

## Executive Summary

Universities do not fail at service visibility because they lack a helpdesk—they fail because service ownership, upstream/downstream dependencies, and real-time outage communication live in conflicting spreadsheets, SharePoint lists, and departmental silos.

**Accord** is **not** a ticketing system and does not compete with your ITSM. It is a lightweight, zero-license **ITSM Companion & Higher-Ed Maturity On-Ramp** that turns decentralized "Shadow IT" into federated partners, gives Service Desk and Operations live blast-radius clarity, and keeps students informed even when campus SSO or networking goes down.

---

## Core Feature Set

### 1. Federated 3-Layer Service Graph (No Neo4j Required)

* **Unified Hierarchy:** Models **Business Capabilities** and **Business Services** → **User Applications**, **Automated Processes (Integrations/ETLs)**, and **Manual Processes** → **Tech Components** (hosted services above compute/OS hosts) in a single PostgreSQL database.
* **Two Analytical Lenses:** Dependency / Blast-Radius View (Hard, Soft, and Hosted-On propagation) and Network / Request View (protocol/port annotations such as `HTTPS :443`, `SFTP :22`, `SMB :445`).
* **Bidirectional Integration Clarity:** Models bidirectional exchanges cleanly as separate `AutomatedProcess` integration nodes with dedicated metadata (`interface_type`, `frequency`, `volume`, `data_format`, `sla_window`).

### 2. Least-Privilege Federation ("Shadow IT" → Federated Partners)

* **4-Level Cumulative RBAC (`Reference` → `Read` → `Write` → `Owner`):** Departments wire apps to shared Central IT building blocks using sanitized `Reference` stubs (`id`, `name`, `node_kind`, `effective_status`)—without exposing hostnames, IPs, patch windows, or security flags.
* **2-Minute Quick Register:** Org-unit-scoped `FederatedPartner` groups register Layer 2 apps and lab servers in under 2 minutes with sanitized vendor picking.
* **Optional Org Unit Hierarchy & Bulk Import:** Supports optional `parent_org_unit_id` nesting plus JSON/CSV bulk onboarding.

### 3. Live Outage Recovery, Health Checks & Out-of-Band Status

* **Event-Driven Status History (`node_statuses`):** Separates operational health (`Direct`, `Propagated`, `HealthCheckOverride`) from node metadata with full historical timelines.
* **3×3 Degradation Matrix:** Deterministic Severity × Frequency mapping.
* **Owner Health Check Verification Broadcast:** IncidentAdmins broadcast one consolidated Entra ID SSO email to Technical Owners, Business Owners, or both to submit **Pass / Fail** and **comments**.
* **Static CDN Public Status Page:** Publishes sanitized `Public` + `Prod` HTML/JSON pages to an external CDN—surviving campus Wi-Fi, Entra ID, or internal container outages with zero login required.

### 4. Built-In Data Hygiene & Adoption Loops

* **Governance Attestation Campaigns (U-23):** Scheduled or ad-hoc Entra ID SSO campaigns stamping `last_verified_at` for audit readiness.
* **"Add Missed Affected System" Outage Hook (U-24):** One-click Entra ID SSO link from outage emails into Quick Register with the impacted upstream component pre-selected.

### 5. Non-Ticketing Boundary & Governance Readiness

* **Configurable External Ticketing Hand-Off:** `Reference` holders click **Report Suspected Issue** to launch your existing helpdesk URL or a pre-populated `mailto:` email.
* **COBIT 2019 & CAUDIT Presets:** Ships with JSON-driven taxonomy presets plus zero-migration dynamic custom fields (`PQC Ready`, `MFA Enabled`, `Data Residency`).
* **DBA-Ready Security Posture:** No runtime DB-init endpoints; idempotent SQL scripts for Dev/Test (`./db-init`) and Production (least-privilege DML runtime account), paired with `/health/live` and `/health/ready`.

---

## Stewardship & Business Continuity

* **Human-Led, Human-Owned, AI-Augmented:** Built with standard **.NET 10 LTS / DDD / EF Core / PostgreSQL / Blazor WASM** patterns and Microsoft security defaults so any standard .NET team can audit, debug, and maintain the codebase directly.
* **Shared Open-Source Maintenance:** Zero university build cost to reach v1.0; adopting institutions share lightweight operational stewardship.