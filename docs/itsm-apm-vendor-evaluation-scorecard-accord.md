# ITSM & APM Vendor Evaluation Scorecard & Co-Existence Strategy: Accord

**Project:** Accord (Higher-Education ITSM Companion & Maturity On-Ramp)\
**Version:** 1.3 (Draft)\
**Purpose:** Objective evaluation rubric for institutional ITSM scoping projects—surfacing hidden departmental licensing walls, CMDB/APM complexity, and status-page gaps—while clarifying how **Accord** complements early-maturity environments and co-exists with mature ITSM platforms.

---

## 1. Higher-Ed ITSM & APM Vendor Evaluation Scorecard

| Evaluation Criterion | Hidden Cost / Risk Trap | Accord (Companion) | ServiceNow | TeamDynamix | Jira Service Mgmt | HaloITSM |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Core Ticketing, SLAs & ITIL** | APM won't replace a helpdesk; buying a helpdesk won't fix CMDB/APM. | **Out of Scope** (Pre-routed URL/`mailto:` hand-off) | **Strongest** | **Strong** | **Strong** | **Strong** |
| **Federated "Shadow IT" Registration (<2 min)** | Per-seat Fulfiller/Agent fees for 20–50 occasional dept staff. | **Native** (Free Entra ID SSO; Quick Register) | **Expensive / Clunky** | **Moderate** | **Moderate** | **Moderate** |
| **Least-Privilege Dependency Picker** | Exposing restricted servers vs. locking self-service. | **Native** (`Reference` sanitized stubs) | **High Effort** | **Moderate** | **Moderate** | **Moderate** |
| **Multi-Layer & Multi-Lens Graph** | Flat CI-to-CI lines without Hard/Soft or Network lenses. | **Native** (3 layers, Dependency + Network/Port) | **Strong (Extra Cost)** | **Good** | **Good** | **Basic–Good** |
| **Out-of-Band Public Status Page** | Internal portals fail when campus Wi-Fi or SSO goes down. | **Native** (Static CDN; zero login) | **Weak / Add-on** | **Basic** | **Add-on SKU** | **Basic** |
| **Complex Outage Recovery & Owner Sign-Off** | Tickets close before app owners verify health. | **Native** (3×3 matrix + SSO Pass/Fail broadcast) | **Custom Build** | **Custom Build** | **Custom Build** | **Custom Build** |
| **Higher-Ed Governance (COBIT/CAUDIT)** | Rigid schemas require consulting for new audit fields. | **Native** (Presets + dynamic custom fields) | **Strong (Extra Cost)** | **Moderate** | **Good** | **Moderate** |
| **Cost & Support Risk** | Hidden AI meters, Data Center EOL, partner fees. | **\$0 license** (Internal .NET/Docker stewardship) | **Highest Cost** | **Mid Cost, Low Admin** | **Mid Cost, Cloud-Only** | **Mid–Low Cost** |

---

## 2. Co-Existence & Institutional Maturity Pathway

1. **Stage 1 — Early Maturity (Simple Helpdesk + Spreadsheets):** Consolidates scattered SharePoint lists and Excel sheets into a single live graph at \$0 license cost, feeding pre-routed tickets into your existing helpdesk.
2. **Stage 2 — ITSM Onboarding & Migration ("Clean Data On-Ramp"):** Crowdsources departmental ownership and cleans up the 3-layer graph *before* ITSM procurement, exporting clean validated records via `/api/v1/nodes` on Day 1.
3. **Stage 3 — Mature ITSM Co-Existence (`ApiManaged` Companion Mode):** Flip `Inventory:Mode = "ApiManaged"` to lock human edits in Accord and keep it running as a zero-license **Visual Multi-Lens Explorer, Owner Health Check Broadcast Engine, and Static CDN Public Status Page**.

---

## 3. Stewardship & Business Continuity Model

*"Accord is human-led, human-owned, and AI-augmented: architected and governed by a senior software lead with 20+ years of experience, adhering to standard Microsoft security guidelines and maintainable .NET/DDD patterns. Universities deploy a turnkey, zero-license container stack with full business continuity—any standard .NET team can debug, audit, and maintain it without relying on AI tooling."*