# Development & Container Architecture Design Document: Accord

**Project:** Open-Source Federated Application Portfolio Management (APM), Blast-Radius Alerting & Dependency-Driven Status Platform for Academic Institutions\
**Version:** 1.2\
**Target Stack:** .NET 10 LTS, ASP.NET Core WebAPI, Blazor WebAssembly, .NET Aspire, EF Core (Npgsql), PostgreSQL 16+, Docker Compose\
**Companion Documents:** User Personas (14 Personas); IT Investment Proposal; Functional Requirements Document (FURPS+ v3.0); Data Model Design Document (v2.3); Security & Governance Design Document (v1.6)

---

## 1. Architecture Overview

The platform is designed as a lean, container-native .NET system orchestrated locally with **.NET Aspire** and deployed to institutional or community hosts via **Docker Compose** (including a managed PostgreSQL container).

```text
+-------------------+      HTTPS / OIDC (Entra ID)      +---------------------------+
|   Browser Users   | <-------------------------------> |        Accord.Web         |
+-------------------+                                   +-------------+-------------+
                                                                      | REST (Periodic Polling)
                                                                      v
+-------------------+      Webhook (Hashed Secret)      +---------------------------+
| Monitoring Tools  | --------------------------------> |        Accord.Api         |
| (Zabbix / Azure)  |                                   |  (ASP.NET Core WebAPI)    |
+-------------------+                                   +-------------+-------------+
                                                                      | EF Core / Npgsql
                                                                      v
                                                        +---------------------------+
                                                        |  PostgreSQL 16+ Container |
                                                        | (Graph + Control Tables)  |
                                                        +-------------+-------------+
                                                                      ^ Polls Control Records
                                                                      | (SKIP LOCKED)
                                                        +-------------+-------------+
                                                        |       Accord.Worker       |
                                                        |   (Background Worker)     |
                                                        +---+---------+---------+---+
                                                            |         |         |
                                              SMTP / Graph  |   Graph |   CDN   | Static HTML/JSON
                                                            v         v         v
                                                     [Email Alerts] [M365] [Public CDN]
                                                                    [Teams] (Zero-Login)
```

---

## 2. .NET Solution Structure

```text
Accord.sln
├── src/
│   ├── Accord.AppHost/              # .NET Aspire orchestrator (local dev + Aspire.Hosting.Docker)
│   ├── Accord.ServiceDefaults/      # Shared OpenTelemetry, health checks, resilience, logging
│   ├── Accord.Domain/               # Pure domain entities, enums (NodeKind, ArchitectureLayer, etc.)
│   ├── Accord.Shared/               # Shared DTOs, API contracts, validation rules (API + Blazor)
│   ├── Accord.ApiClient/            # Shared typed HTTP client library (Entra api.node.write auth + Node/Edge CRUD)
│   ├── Accord.Infrastructure/       # EF Core DbContext, Npgsql configs, migrations, recursive CTEs
│   ├── Accord.Api.Core/             # Server-side application and authorization services
│   ├── Accord.Api/                  # ASP.NET Core WebAPI, Entra ID auth, RBAC policies
│   ├── Accord.Web.Core/             # Browser-side API services used by the UI
│   ├── Accord.Web/                  # Blazor WebAssembly client, MSAL auth, Cytoscape.js interop
│   └── Accord.Worker/               # Standalone Worker Service polling PostgreSQL control records
├── connectors/
│   ├── Accord.Connector.SharePoint/ # Containerized connector syncing SharePoint Lists via Microsoft Graph
│   └── Accord.Connector.Csv/        # Containerized connector syncing mounted CSV files / drops
├── tests/
│   ├── Accord.UnitTests/            # Domain logic, RBAC resolution, status propagation tests
│   └── Accord.IntegrationTests/     # Testcontainers (PostgreSQL) recursive CTE & API tests
├── deploy/
│   └── docker-compose.yml           # Generated / maintained Compose stack for self-hosting
└── .github/workflows/               # Build and publish demo container images to Docker Hub
```

---

## 3. .NET Aspire & Docker Compose Container Topology

### 3.1 Local Development with .NET Aspire (`Accord.AppHost`)

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("accord-pgdata")
    .AddDatabase("accorddb");

var api = builder.AddProject<Projects.Accord_Api>("api")
    .WithReference(postgres)
    .WaitFor(postgres);

builder.AddProject<Projects.Accord_Worker>("worker")
    .WithReference(postgres)
    .WaitFor(postgres);

builder.AddProject<Projects.Accord_Web>("web")
    .WithReference(api);

// Enables emitting docker-compose.yml via Aspire CLI / Docker Compose publisher
builder.AddDockerComposeEnvironment("compose");

builder.Build().Run();
```

### 3.2 Production Docker Compose Stack (4 Containers)

| Container | Base Image / Runtime | Responsibility | Exposed? |
| :--- | :--- | :--- | :--- |
| **`postgres`** | `postgres:16-alpine` | Primary relational + recursive graph + control-record database with persistent named volume. | Internal only |
| **`api`** | `mcr.microsoft.com/dotnet/aspnet:10.0` | REST API, Entra ID JWT validation, in-app RBAC, inbound webhooks (Phase 2). | HTTPS (via proxy) |
| **`web`** | `nginx:alpine` (serving Blazor WASM static bundle) | Serves the compiled Blazor WASM SPA and runtime `appsettings.json` (API base URL + Entra ClientId/TenantId). | HTTPS (via proxy) |
| **`worker`** | `mcr.microsoft.com/dotnet/runtime:10.0` | Processes transactional control records, sends consolidated outage/health-check email, activates/resolves due planned outages, and writes the private local public-status HTML artifact. External publication remains deferred. | Internal only |

---

## 4. Worker Container & Control-Record Polling Pattern

The platform uses **PostgreSQL as a durable transactional control queue** between `Accord.Api` and `Accord.Worker`:

1. **Main App Writes Control Records (`Accord.Api`):** In a single PostgreSQL transaction, the WebAPI persists the outage/update, recomputes `effective_status` + `outage_impact_snapshots`, and inserts a pending record into `dispatch_control_records`. The implemented event contracts cover outage lifecycle, health-check changes, and public-status refreshes; Teams, external CDN, and attestation events remain planned.
2. **Worker Claims & Deduplicates (`Accord.Worker`):** Claiming and moving the record to `Processing` is one transaction. The unique notification-log key `(dispatch_control_record_id, recipient_user_id, channel)` prevents duplicate log/delivery on reprocessing after an acknowledged send.

```sql
WITH candidates AS (
    SELECT id
    FROM dispatch_control_records
    WHERE processing_status = 0
      AND (next_attempt_at IS NULL OR next_attempt_at <= NOW())
    ORDER BY created_at, id
    FOR UPDATE SKIP LOCKED
    LIMIT 20
)
UPDATE dispatch_control_records AS job
SET processing_status = 1,
    attempt_count = job.attempt_count + 1,
    processing_started_at = NOW()
FROM candidates
WHERE job.id = candidates.id
RETURNING job.*;
```

3. **Email Dispatch:** The worker consolidates affected node names per owner/subscriber, applies per-node email preferences and per-incident mutes, uses a stable message identifier, and records per-recipient outcomes in `notification_logs`. It supports health-check requested/responded events through the same queue. Delivery is at-least-once across a process crash after SMTP acceptance and before the success log commits.
4. **Retries & Dead-Lettering (R-03):** Capped exponential backoff records the next attempt; attempts beyond the configured maximum are marked `DeadLetter`. A reaper resets records stuck in `Processing` for more than five minutes. Automated planned-outage transitions share the inventory advisory transaction lock and audit an explicitly configured service user.
5. **Local Public Status Artifact:** The worker exports only active nodes with a non-empty public display name, `VisibilityTier.Public`, and `EnvironmentType.Prod`. It atomically replaces `index.html` in `src/Accord.Api/App_Data/PublicStatus` by default, outside the static web root. A separately deployed worker must set `PublicStatus__OutputDirectory` to an absolute writable private folder. The app preview uses an authenticated JSON projection and renders the page as Blazor UI; it never serves the artifact HTML.
6. **Future Integrations:** M365 Teams synchronization and external static-site/CDN publication are not implemented. The local artifact does not provide out-of-band availability; select and validate an external publisher in the deferred follow-up task before public deployment.

The task 6 PostgreSQL integration suite measures a single local worker delivering an eligible alert within the documented P-04 target of 60 seconds. This is a bounded test condition, not a production-capacity or SMTP-provider availability guarantee.

---

## 5. Backend (`Accord.Api`) & Frontend (`Accord.Web`) Design Details

### 5.1 Backend Key Patterns

* **Thin Minimal APIs / Controllers + Application Services:** Business logic lives in stateless, testable DDD services with `virtual` methods.
* **Centralized `NodeAuthorizationService`:** Registered directly in DI; evaluates Entra ID privileged `roles` claims, `node_group_permissions`, and `visibility_tier`.
* **Lightweight Status Polling (`GET /api/status/summary`):** Polled every 30–60s and on tab focus (no SignalR/WebSockets).
* **CSV Export Engine (U-17):** Streams UTF-8 CSV directly from recursive CTE results with optional contact columns and dynamic custom fields.
* **Node Integration REST API & API-Managed Mode (INT-05 / SEC-05):** Versioned `/api/v1/nodes` endpoints protected by `[Authorize(Roles = "api.node.write")]` for machine-to-machine syncs.

### 5.2 Connector Ecosystem & Shared API Client (`Accord.ApiClient`)

* **`Accord.ApiClient`:** Shared .NET client library handling Entra ID Client Credentials (`api.node.write`), token refresh, Polly retries, and typed Node/Edge CRUD.
* **`Accord.Connector.SharePoint`:** Syncs SharePoint Online lists via Microsoft Graph and writes back the returned UUID to an `AccordNodeId` column.
* **`Accord.Connector.Csv`:** Syncs CSV file drops using JSON column mappings and persists `AccordNodeId` for idempotent updates.
* **Docker Compose Profiles:** Core 4 containers run by default; optional connectors use profiles (`connector-sharepoint`, `connector-csv`).

---

## 6. Configuration, Secrets & Open-Source GitHub Workflow

* **Zero Institutional Data in Git (CON-01):** Only application code, default COBIT 2019 / CAUDIT seed JSON files, and `.env.example` live in Git.
* **CI/CD Pipeline (GitHub Actions):** PR checks run `dotnet build`, `Accord.UnitTests`, and `Accord.IntegrationTests` (Testcontainers PostgreSQL 16). Releases publish multi-arch images (`accord-api`, `accord-web`, `accord-worker`, `accord-connector-sharepoint`, `accord-connector-csv`) to `ghcr.io`.