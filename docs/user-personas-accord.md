# User Personas: Accord

**Project:** Open-Source Federated Application Portfolio Management (APM), Blast-Radius Alerting & Dependency-Driven Status Platform for Academic Institutions\
**Version:** 1.0\
**Companion Documents:** Functional Requirements Document (FURPS+ v3.0); Security & Governance Design Document (v1.6); Data Model Design Document (v2.3); Interface Requirements Document (UI) (v1.0)

---

## 1. Operations & Infrastructure

### 1. Marcus Vance — Senior Systems Engineer *(Central IT)*

* **Privileged Role:** `IncidentAdmin`
* **Typical Group(s):** `Central-IT-Infra` (`Owner` on Layer 1 servers, databases, IdP)
* **Goals:**
  * Log an unplanned outage in under 30 seconds (U-01) and immediately see downstream blast radius.
  * Know which departmental apps and business capabilities rely on a server before patching or rebooting it (U-08, U-12).
  * Broadcast one consolidated **Request Health Check** during recovery instead of chasing owners in Teams/email (U-21).
* **Pain Points:** Conflicting spreadsheets, surprise calls from angry professors after maintenance, and fragmented alert fan-out.

### 2. Tanya Kowalchuk — Network Administrator *(Central IT)*

* **Privileged Role:** `IncidentAdmin`
* **Typical Group(s):** `Central-IT-Network` (`Owner` on network, WAF, firewalls, Wi-Fi)
* **Goals:**
  * Use the **Network / Request View** lens (U-20) to inspect caller-to-callee protocols and ports (`HTTPS :443`, `SFTP :22`, `SMB :445`).
  * Map pure infrastructure services (like Campus Wi-Fi) directly from Layer 1 `TechComponent` to Layer 3 `BusinessService`.
* **Pain Points:** Undocumented firewall exceptions and unclear ownership of campus-wide network dependencies.

### 3. Greg Kowalski — Central IT Director *(IT Operations Management)*

* **Privileged Role:** `IncidentAdmin`
* **Typical Group(s):** `IT-Operations-Mgmt` (`Read`/`Write` on Layers 1–2)
* **Goals:**
  * Preview maintenance conflicts against Tier-1 academic calendars (registration, grading) before approving changes (U-12).
  * Export impacted components with owner contacts to CSV for change-management planning (U-17).
  * Maintain a zero-license, low-drama tool that co-exists cleanly with the institution's ITSM.
* **Pain Points:** Paying high per-seat Fulfiller/Agent licenses for occasional departmental contributors; blind spots across Shadow IT.

---

## 2. Application Development & Federated IT

### 4. Liam Patel — Senior Software Developer *(Central IT)*

* **Privileged Role:** *(None — standard authenticated user)*
* **Typical Group(s):** `Central-IT-Dev` (`Owner`/`Write` on custom apps & ETLs)
* **Goals:**
  * Model bidirectional integrations cleanly as separate `AutomatedProcess` nodes with `integration_profiles` metadata (frequency, volume, SLA window).
  * View upstream dependencies and planned maintenance windows on his **My Services** dashboard (U-10).
* **Pain Points:** Surprise schema/auth changes breaking nightly batch jobs and unclear upstream ownership.

### 5. Priya Nair — Departmental IT Coordinator *(Faculty of Science — "Shadow IT" Partner)*

* **Privileged Role:** *(None — standard authenticated user)*
* **Typical Group(s):** `Faculty-Science-IT` (`FederatedPartner`; `can_create_nodes = true` for her `org_unit_id`)
* **Goals:**
  * Register a departmental lab app or SaaS tool in under 2 minutes via **Quick Register** (U-02) with zero audit jargon.
  * Link to Central IT building blocks via sanitized `Reference` stubs without needing access to restricted IPs or hostnames.
  * Receive **one consolidated email** when an upstream dependency impacts multiple Science apps (U-13), with a one-click **"Not Actually Affected"** mute/review link (S-02) and **"Add Missed Affected System"** link (U-24).
* **Pain Points:** Alert fatigue, intimidating enterprise CMDB tools, and feeling policed rather than partnered with by Central IT.

---

## 3. Service Desk & Front-Line Support

### 6. Samira Al-Mansoor — Service Desk Team Lead

* **Privileged Role:** `ServiceDesk`
* **Typical Group(s):** `Service-Desk` (Global read across operational triage views)
* **Goals:**
  * Use the single-screen **Service Desk Triage View** (`/triage`) to see Direct vs. Effective status, root-cause links, owner contacts, and routing queues across Layers 1–3 (U-05).
  * See owner Pass/Fail health-check comments directly in the outage timeline before declaring services recovered (U-21).
* **Pain Points:** Guessing whether a ticket is an isolated user issue or a cascading upstream outage.

### 7. Devon Brooks — Service Desk Technician *(Tier 1)*

* **Privileged Role:** `ServiceDesk`
* **Typical Group(s):** `Service-Desk` (Global read across operational triage views)
* **Goals:**
  * Search colloquial **aliases** and common names to quickly find the right app, live health status, Knowledgebase link, and ITSM `ticket_category_queue` (U-05).
  * Hand off suspected upstream issues to the right queue without digging through outdated wikis.
* **Pain Points:** Jargon-heavy server names that don't match what students and faculty actually call campus tools.

---

## 4. Governance, Risk & Cybersecurity

### 8. Elena Rostova — Director of IT Governance

* **Privileged Role:** `GovernanceAdmin`
* **Typical Group(s):** `IT-Governance` (`Owner` on Layer 3 `BusinessCapability` nodes)
* **Goals:**
  * Configure **COBIT 2019** or **CAUDIT** presets (F-11), UI label overrides (S-04), and zero-migration dynamic custom fields (S-05).
  * Launch scheduled **Governance Attestation Campaigns** (U-23) that stamp `last_verified_at` for audit readiness.
  * Track single-point-of-failure risks (e.g., Tier-1 capabilities without secondary technical owners) on the Governance dashboard (U-15).
* **Pain Points:** Annual manual spreadsheet audits and rigid CMDB schemas that require developer time for every new compliance question.

### 9. Nadia Osei — Cybersecurity Analyst

* **Privileged Role:** `GovernanceAdmin`
* **Typical Group(s):** `Cybersecurity` (`Read` on all nodes; `Write` security fields)
* **Goals:**
  * Query dynamic security custom fields (`MFA Enabled`, `PQC Ready`, `WAF Enabled`, `Data Residency`) and inspect the **Network / Request View** lens for exposed perimeters (U-20, S-05).
  * Review Phase 2 vendor vetting survey submissions before approving new SaaS tools (U-19, SEC-04).
* **Pain Points:** Undocumented internet-facing Shadow IT apps and unmaintained vendor security posture records.

---

## 5. Academic Business Units, Leadership & Public

### 10. Hannah Bergman — Registrar Systems Analyst

* **Privileged Role:** *(None — standard authenticated user)*
* **Typical Group(s):** `Registrar-Systems` (`Write` on SIS apps & integrations)
* **Goals:**
  * Monitor SIS integration feeds (`AutomatedProcess`) and verify recovery health checks during critical registration and grading periods (U-21).
  * Check the maintenance conflict calendar before approving system windows (U-11, U-12).
* **Pain Points:** Silent failures in upstream ETL/identity feeds right before enrollment deadlines.

### 11. Linda Okafor — University Registrar *(Business Owner)*

* **Privileged Role:** *(None — standard authenticated user)*
* **Typical Group(s):** `Registrar-Business` (`Read` on Registrar capabilities)
* **Goals:**
  * View plain-English health status for registration, grading, and transcript capabilities without technical jargon (U-03).
  * Receive timely scheduled-maintenance banners and confirm operational readiness via SSO Health Check links (U-14, U-21).
* **Pain Points:** Technical outage emails full of server acronyms that don't explain whether students can actually register for classes.

### 12. Dr. David Chen — Associate Dean *(Faculty Business Owner)*

* **Privileged Role:** *(None — standard authenticated user)*
* **Typical Group(s):** `Faculty-Deans` (`Read` on Faculty capabilities)
* **Goals:**
  * Land on a clean **My Services** dashboard showing only his faculty's capabilities and live upstream outages (U-10).
  * Receive consolidated, plain-English alerts summarizing faculty impact (U-03, U-13).
* **Pain Points:** Receiving too many irrelevant IT alerts or learning about an LMS outage from faculty complaints first.

### 13. Catherine Tremblay — Chief Information Officer *(CIO)*

* **Privileged Role:** *(None — standard authenticated user)*
* **Typical Group(s):** `Executive-Leadership` (`Read` on Executive dashboards)
* **Goals:**
  * Identify impacted Tier-1 academic missions within 15 seconds (U-05).
  * Present reliable, board-ready COBIT/CAUDIT risk and institutional continuity summaries with zero vendor lock-in (U-15, INT-04).
* **Pain Points:** Expensive commercial ITSM add-ons, failed CMDB rollouts, and lack of clear executive visibility during major incidents.

### 14. Jordan Morales — Undergraduate Student *(Public / Community)*

* **Privileged Role:** *(Unauthenticated)*
* **Typical Group(s):** *(None)*
* **Goals:**
  * Confirm within 5 seconds on a mobile browser over cellular data whether Campus Wi-Fi, LMS, or Registration is down (U-03, U-04, P-03).
* **Pain Points:** Internal status pages that fail when campus Wi-Fi or Entra ID SSO goes down (solved by the zero-login static CDN Public Status Page — R-01).