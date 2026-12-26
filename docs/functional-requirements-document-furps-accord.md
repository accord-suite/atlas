# Functional Requirements Document (FURPS+): Accord

**Project:** Open-Source Federated Application Portfolio Management (APM), Blast-Radius Alerting & Dependency-Driven Status Platform for Academic Institutions\
**Version:** 3.0 (Draft — Strict FURPS+ Refactor)\
**Target Delivery:** End of Year (EOY) 2027\
**Companion Documents:** User Personas — Accord; IT Investment Proposal — Accord

---

## 1. Classification Rules

* **F — Functionality (Core MVP Only):** Capabilities without which the application is non-functional.
* **U — Usability:** Human factors, workflow speed, dashboards, visual maps, calendars, plain-English translation.
* **R — Reliability:** Out-of-band resilience, fault tolerance, status accuracy, graph integrity.
* **P — Performance:** Query latency, polling cadence, page load times, alert throughput.
* **S — Supportability:** Operational maintainability, data hygiene, auditability.
* **+ Extensions:** **SEC** (Security), **INT** (Interface), **IMP** (Implementation), **PHY** (Deployment), **CON** (Constraints).

---

## 2. Requirement Traceability Summary (65 Requirements)

| FURPS+ Category | Requirement Count | Must Have | Should Have | Could Have |
| :--- | :--- | :--- | :--- | :--- |
| **F — Functionality (Core MVP)** | 12 | 12 | 0 | 0 |
| **U — Usability** | 24 | 10 | 13 | 1 |
| **R — Reliability** | 5 | 5 | 0 | 0 |
| **P — Performance** | 4 | 3 | 1 | 0 |
| **S — Supportability** | 5 | 0 | 5 | 0 |
| **+ Security (SEC)** | 5 | 3 | 1 | 1 |
| **+ Interface (INT)** | 5 | 1 | 2 | 2 |
| **+ Implementation (IMP)** | 2 | 1 | 1 | 0 |
| **+ Physical / Deployment (PHY)** | 1 | 1 | 0 | 0 |
| **+ Design & Business Constraints (CON)** | 2 | 2 | 0 | 0 |
| **Total** | **65** | **38** | **23** | **4** |

---

## 3. Core Highlights by Category

* **Functionality (F-01 to F-12):** 3-layer architecture hierarchy (`TechComponent`, `UserApplication`, `AutomatedProcess`, `ManualProcess`, `BusinessService`, `BusinessCapability`); departmental self-registration; centralized infra linking; Direct vs. Effective status propagation; automated blast-radius traversal; outage lifecycle management; consolidated alert fan-out; scoped internal/public status views; criticality tiering; COBIT/CAUDIT alignment tagging; environment/lifecycle separation; default COBIT 2019 & CAUDIT presets.
* **Usability (U-01 to U-24):** <30s outage logging; <2m Quick Register; plain-English status views; zero-login mobile status page; single-screen Service Desk triage; WCAG 2.1 AA; Cytoscape.js Graph Map; Server Impact Popup; 1-click email generation; My Services dashboard; outage calendar; maintenance conflict preview; consolidated alerts; maintenance banners; COBIT risk dashboard; optional M365 Teams sync; CSV export; Application Catalogue & Integrations views; Phase 2 Vendor Vetting Survey; 6-lane Layered Flow Explorer with Dependency & Network/Request lenses; Owner Health Check Verification broadcast; optional org unit hierarchy & bulk import; Governance Attestation Campaigns; "Add Missed Affected System" outage hook.
* **Reliability, Performance & Supportability:** 99.9%+ out-of-band static CDN status resilience (R-01); thundering-herd protection (R-02); durable background jobs with retries (R-03); cycle-safe DAG (R-04); Hard vs. Soft propagation (R-05); <200ms recursive CTE queries (P-01); 30–60s HTTP polling (P-02); <2s mobile public page load (P-03); <60s alert dispatch/CDN publish (P-04); self-healing hygiene (S-01); "Not Actually Affected" escape hatch (S-02); audit logs (S-03); configurable taxonomy labels (S-04); dynamic custom fields (S-05).
* **Security, Interface, Stack & Constraints:** Entra ID OIDC SSO (SEC-01); federated RBAC (SEC-02); 3-tier visibility (SEC-03); tokenized Phase 2 vendor survey (SEC-04); `api.node.write` App Role (SEC-05); static CDN export (INT-01); Microsoft Graph Teams sync (INT-02); deferred Phase 2 inbound webhooks (INT-03); CSV/PDF executive export (INT-04); versioned REST API with `ApiManaged` mode (INT-05); .NET 10 / Blazor WASM / EF Core / PostgreSQL (IMP-01); Cytoscape.js JS Interop (IMP-02); Docker/OCI containers (PHY-01); OSI open-source GitHub stewardship (CON-01); zero net-new licensing footprint (CON-02).