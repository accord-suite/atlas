# Coding Standards: Accord

**Status:** Draft (Revised)\
**Target:** .NET 10 LTS, ASP.NET Core Web API, Blazor WebAssembly, .NET Aspire, EF Core (Npgsql), and PostgreSQL 16+\
**Companion Documents:** [Development and container architecture](architecture-containers.md), [Data model](data-model.md), [Security and governance](security-governance.md), [Technical specifications](technical-specs.md), [Interface requirements (UI)](interface-requirements-ui.md)

---

## 1. Purpose and Scope

These standards guide new **Accord** code. They establish conventions for anemic data models, focused concrete services, feature-oriented organization, persistence guardrails, configuration, and Razor components while preserving the browser/API boundary.

In this document **must** denotes a standard for new code; **should** denotes a preferred default that can be changed with a documented reason. The accompanying Accord design documents govern product requirements, security policy, and deployment. Resolve any conflict with them explicitly rather than silently changing the design.

---

## 2. Core Conventions

* **Anemic data models + stateless DDD services:** Name and locate models by their role (domain, persistence, API contract, UI state, or options). Keep business rules, authorization, and validation inside stateless, testable services rather than embedded in entities or complex value objects.
* **Concrete services with `virtual` methods:** Do **not** create single-implementation `IFoo` interfaces for concrete DDD services. Register concrete classes directly in DI and mark public service methods `virtual` to preserve clean mocking seams.
* **Feature-oriented organization:** Organize code around business capabilities with explicit module boundaries and constructor-injected dependencies.
* **Thin endpoints & UI boundaries:** Separate substantial component logic from Razor markup. Razor components and code-behind call injected `Accord.Web.Core` services; those services own API requests using `Accord.Shared` contracts.
* **Short-lived contexts & server-owned transactions:** Use real async I/O, pass `CancellationToken`, maintain nullable correctness, and test behavior and boundaries against real PostgreSQL.

See [Section 12](#12-illustrative-code-examples) for self-contained examples.

---

## 3. Architecture and Module Boundaries

Accord is a **modular application**. Business capabilities are developed as cohesive modules within a coordinated monorepo (`accord-suite/accord`) and share a deployment and operational model where appropriate. It does **not** mean everything runs in one process: Accord's browser client (`Accord.Web`), API (`Accord.Api`), worker (`Accord.Worker`), and optional connectors are distinct hosts with explicit communication boundaries.

* Organize each capability around its business responsibility (e.g., inventory, dependency graph, authorization, outages, notifications, attestations). Place its models, services, endpoints, and tests together within the appropriate projects.
* Each module owns its invariants and operations. Another module calls an exposed service or contract; it must not manipulate another module's internal tables or mutable objects as a shortcut. Shared PostgreSQL is not permission to bypass ownership.
* Keep cross-module contracts small and explicit. Avoid circular dependencies, a general-purpose `Common` dumping ground, and new projects for every class. Promote code to a shared project only when it is genuinely shared and stable.
* Module boundaries are logical, not necessarily separate assemblies. Start with feature folders in the existing projects; introduce a dedicated project only when it provides a useful enforceable boundary.
* Keep a single authoritative implementation of business rules on the server. Client-side checks are for user experience and never replace server validation or authorization.
* Cross-process work follows explicit contracts. For API-to-worker dispatch, preserve the transactional control-record pattern (`dispatch_control_records`); do not make an in-memory service call across processes.

### Dependency Direction

| Consumer | Allowed dependencies and responsibility |
| :--- | :--- |
| `Accord.Domain` | Anemic domain types, enums, and constants; no WebAssembly, HTTP, EF Core, or database-provider dependencies. |
| `Accord.Shared` | Transport contracts (DTOs) and portable validation; no EF entities, server secrets, or server-only services. |
| `Accord.Infrastructure` | Persistence (`DbContext`, EF configurations, migrations, raw SQL recursive CTEs) and integration implementations; may use `Accord.Domain`. Must not depend on Web, API endpoint code, or Worker host code. |
| `Accord.Api.Core` | Server-side application and authorization services; may use `Domain`, `Shared`, and `Infrastructure`, but not API or browser hosts. |
| `Accord.Api` | Composition root, thin HTTP controllers, cookies, and host configuration; uses `Accord.Api.Core` and server infrastructure. |
| `Accord.Web.Core` | Browser-safe services in `Services` that own all calls to `Accord.Api` and exchange `Accord.Shared` contracts. Never depend on server-only projects, database access, or secrets. |
| `Accord.Web` | Browser UI, presentation state, and browser-safe host configuration. Invoke injected `Accord.Web.Core` services for all API reads and writes; never issue HTTP requests from components or code-behind. |
| `Accord.Worker` | Background host and job orchestration using server-side services and `Infrastructure`. Must reuse explicit server-side contracts or call the API rather than duplicating business rules. |
| `Accord.ApiClient` and connectors | Typed HTTP integration reusing `Accord.Shared` contracts (never duplicating request/response records). The machine-to-machine `api.node.write` client-credentials flow is strictly for trusted server-side connectors, never the browser. |
| `Accord.AppHost` and `Accord.ServiceDefaults` | .NET Aspire local host composition and shared OpenTelemetry/health/resilience defaults; neither owns business rules. |

Project references must not bypass these boundaries through transitive references. Keep infrastructure details out of domain and public contract signatures. Reuse an appropriate server-side application library rather than making one executable host reference another.

---

## 4. Solution and Feature Structure

Match root namespaces directly to their project/assembly names to keep IDE refactoring, `dotnet new`, and AI coding agents consistent across the monorepo.

```text
src/
  Accord.Domain/
    Inventory/                    # Namespace: Accord.Domain.Inventory
  Accord.Shared/
    Inventory/                    # Namespace: Accord.Shared.Inventory
  Accord.Infrastructure/
    Persistence/
      Configurations/             # EF Core mappings and constraints
      Migrations/
  Accord.Api.Core/
    Features/
      Inventory/
        InventoryService.cs       # Namespace: Accord.Api.Core.Features.Inventory
  Accord.Api/
    Features/
      Inventory/
        InventoryController.cs    # Thin HTTP adapter
  Accord.Web.Core/
    Services/
      InventoryApiService.cs     # Browser-to-API service
  Accord.Web/
    Features/
      Inventory/
        InventoryPage.razor       # Namespace: Accord.Web.Features.Inventory
        InventoryPage.razor.cs    # Code-behind when logic warrants it
  Accord.Worker/
    Dispatch/                     # Namespace: Accord.Worker.Dispatch
tests/
  Accord.UnitTests/
  Accord.IntegrationTests/
```

* Use **`Accord.<Project>.<Feature>`** as the namespace pattern (e.g., `Accord.Domain.Inventory`, `Accord.Api.Features.Inventory`). Do **not** force `Accord.Atlas.*` onto shared projects or non-Atlas modules (such as `Status`, `Ledger`, `Triage`, or `Pulse`).
* Keep related files and namespaces aligned with their feature. Browser API services belong in `Accord.Web.Core/Services`; other project-level `Models` and `Services` folders are appropriate only for small, truly shared code.

---

## 5. Model Standards

### 5.1 Separate Model Roles

| Model | Location | Rules |
| :--- | :--- | :--- |
| Domain model / enum | `Accord.Domain`, in its owning feature | Plain C# POCOs/records and enums representing domain state. No HTTP, UI, or EF-specific attributes/behavior. |
| Persistence mapping | `Accord.Infrastructure` | Configure tables, relationships, indexes, query filters, and provider-specific details via EF Core fluent configuration (`IEntityTypeConfiguration<T>`). Never expose persistence-only records as API responses. |
| Request/response contract | `Accord.Shared`, in its feature | Define the minimum wire shape for a specific operation or audience. Use separate request and response types when their fields or permissions differ. |
| UI state or form model | `Accord.Web`, near the component | Represent transient form, loading, selection, and display state. Convert to/from API contracts at the boundary. |
| Configuration options | Near the owning host or integration | Bind one named configuration section to a focused options type. Browser options contain public values only. |

Do not bind incoming requests directly to EF entities or send entities to the browser. Explicitly map or project only fields allowed for that caller. Restricted/`Reference`-only views and public CDN exports must use separate, sanitized projections per the security document.

### 5.2 Shape, Names, and Validation

* Use PascalCase for types, public members, and namespaces; camelCase for parameters and local variables; `_camelCase` for private instance fields. Suffix asynchronous methods with `Async` (e.g., `GetNodeAsync`).
* Use descriptive names such as `CreateNodeRequest`, `NodeReferenceResponse`, `NodeDetailsResponse`, and `DatabaseOptions`.
* Enable nullable reference types and initialize required properties and collections. Mark genuinely optional values nullable; do not suppress warnings to hide missing initialization.
* Prefer explicit data types over strings for IDs, dates, status, and bounded choices.
* Apply transport-format and basic field validation at the API boundary. Validate business invariants and authorization in server-side services, regardless of UI validation. Database constraints are the final integrity guard, not the only validation.
* Avoid complex rich-domain value objects in EF entities unless explicitly warranted; prefer plain scalar properties validated in services to avoid unnecessary EF value converters.
* Treat request and response contracts as public interfaces: add fields compatibly when possible, avoid exposing internals, and manage breaking changes through versioned API routes (`/api/v1/...`).

---

## 6. Services and Dependency Injection

* Name a service for a cohesive capability or use case (`NodeService`, `NodeAuthorizationService`, `SmtpEmailDispatchService`), not for a generic layer.
* Put business workflows, authorization decisions, persistence coordination, and transaction boundaries in server-side application services. HTTP endpoints adapt HTTP to those operations; Razor components manage presentation and interaction.
* Use constructor injection for service dependencies. Register services at the host composition root or in focused module registration extensions.
* **Concrete services by default:** Register concrete DDD service classes directly in DI (`AddScoped<NodeService>()`). Mark public methods `virtual` (and include a `protected` parameterless constructor where helpful) to support Moq/NSubstitute dynamic proxy mocking in unit tests. Reserve C# interfaces strictly for genuine multi-implementation polymorphism (e.g., swappable CDN publisher targets).
* Make services stateless unless state has an explicit lifecycle and owner. Never capture a scoped dependency in a singleton; a worker creates a DI scope for each batch or unit of work. In Blazor WebAssembly, a `Scoped` service lasts for the browser app lifetime, not a server request.
* Use `IHttpClientFactory` or typed clients for outbound HTTP with explicit timeout, cancellation, and resilience policies. Note that in Blazor WebAssembly, MSAL `BaseAddressAuthorizationMessageHandler` attaches tokens to the configured client. Do not retry non-idempotent operations blindly.
* Use real async I/O and pass `CancellationToken` to database and network calls where supported. Do not wrap blocking I/O in `Task.FromResult`; do not use `async void` except where an event signature requires it.
* Do not perform database or network calls in constructors. Report expected validation, not-found, conflict, and authorization outcomes explicitly; let unexpected failures reach centralized error handling. Never turn an error into a success-shaped empty result.

---

## 7. Persistence and Transactions (PostgreSQL / EF Core)

* `Accord.Infrastructure` owns `DbContext`, EF configuration, migrations, and PostgreSQL-specific queries. API and worker hosts obtain short-lived contexts through DI or a factory; never share a context across concurrent operations.
* **UUIDv7 primary keys:** Generate all primary keys client-side in C# using `Guid.CreateVersion7()` and configure them with `ValueGeneratedNever()` in EF Core.
* **Global `DeleteBehavior.Restrict`:** Iterate over all foreign keys in `OnModelCreating` and enforce `DeleteBehavior.Restrict`. Cascade deletes must fail with a database/application error.
* **Soft deletes (`deleted_at`) & filtered unique indexes:** Core entities inherit `deleted_at` (`timestamptz?`) as the sole soft-delete state marker; `deleted_by_user_id` (`uuid?`) is optional audit attribution. The global EF Core query filter excludes deleted records from ordinary lists, searches, and relationship selectors. Authorized direct-by-ID detail views may explicitly bypass that filter, but must visibly show the deleted state and timestamp; continue enforcing authorization. Unique constraints on soft-deletable entities **must** use PostgreSQL filtered unique indexes (`WHERE deleted_at IS NULL`). Raw SQL recursive CTEs bypass EF query filters and **must** explicitly include `deleted_at IS NULL` in both anchor and recursive steps.
* **Production runtime DDL is prohibited:** The production API account (`accord_app`) must have least-privilege DML only; production ships DBA-run idempotent SQL scripts (`dotnet ef migrations script --idempotent`). The loopback-only development demo may explicitly enable its SystemAdmin-persona update endpoint using a separate migration connection, for fictional data only. Persona selection is not authentication; this demo endpoint must not be used as a production authorization mechanism.
* **Atomic updates + control records:** Persist domain updates and `dispatch_control_records` inserts in the same database transaction. Worker processing must use `FOR UPDATE SKIP LOCKED`, deduplication checks, exponential backoff, and the 5-minute Stuck-Job Reaper.
* Query only what the use case needs (`AsNoTracking()` for reads; tracked entities for deliberate updates). Honor visibility and authorization in both queries **and** projections.
* Test provider-specific queries, CTEs, filtered indexes, and constraints against real PostgreSQL (Testcontainers), never solely an EF InMemory provider.

---

## 8. Blazor WebAssembly and HTTP Boundaries

* Keep `.razor` files focused on markup, binding, accessibility, and presentation. For substantial component logic, use an adjacent `.razor.cs` partial class.
* **Thin Fluent UI wrappers:** Wrap high-churn Microsoft Fluent UI Blazor primitives (Dialogs, Toasts, DataGrids) in lightweight local components (e.g., `<AccordDialog>`, `<AccordDataGrid>`) to isolate upstream version changes.
* **No SignalR / No WebSockets:** Internal dashboards refresh via lightweight stateless HTTP polling (`GET /api/status/summary` every 30–60 seconds and on browser tab focus via Page Visibility API). Do not introduce SignalR hubs or persistent WebSockets.
* **Minimal isolated JS Interop:** Restrict custom JavaScript strictly to `cytoscapeInterop.js`, `layeredFlowInterop.js`, and small browser helpers (`browserUtils.js`).
* Put all browser-to-API request construction, sending, and response deserialization in services under `Accord.Web.Core/Services`. Register those services in DI; Razor files and their code-behind call service methods for every API read and write, never `HttpClient`, request URLs, or direct HTTP calls. Keep presentation state and interaction in `Accord.Web`. Use `Accord.Shared` contracts over HTTPS outside the local demo. Browser code must never reference `DbContext`, connection strings, server secrets, or server-only services.
* Handle loading, empty, validation, authorization, and error states explicitly. Cancel obsolete requests when practical, avoid updating disposed components, and dispose owned subscriptions.
* Meet WCAG 2.1 Level AA requirements (never rely on color alone for status/risk). Never rely on hidden controls or client-side role checks as authorization.

---

## 9. Configuration, Security, and Diagnostics

* Bind named configuration sections to focused options and validate required server settings at startup. Keep secrets outside source control and browser-delivered assets.
* Apply deny-by-default authorization (`VisibilityTier.Restricted = 0` default) and SSO-always Entra ID authentication for all interactive actions (zero-login magic links are prohibited). Separate authentication (`roles` claims) from resource-level authorization (`groups` / `node_group_permissions`).
* **Error handling contract:** Return RFC 7807 `ProblemDetails` for expected 400/401/403/404/409 errors. For unhandled HTTP 500 errors, return `{ "status": 500, "reason": "...", "traceId": "..." }` (emitting detailed reasons only in `Development` or to authenticated `SystemAdmin` users).
* **Split health probes:** Expose `/health/live` (trivial 200 OK process liveness check) and `/health/ready` (verifies database connectivity and expected schema/seed version, logging detailed diagnostics via `ILogger<T>` to stdout/stderr).
* Never log credentials, access tokens, sensitive payloads, or premature success before a transaction commits or an external action completes.

---

## 10. Tests and Review Expectations

* Add focused unit tests for service outcomes, authorization decisions, status propagation, and edge cases. Name tests for observable behavior.
* Add PostgreSQL-backed Testcontainers integration tests for EF mappings, migrations, soft-delete filters, `DeleteBehavior.Restrict`, recursive CTE cycle safety, transaction boundaries, and `dispatch_control_records` locking.
* Add API tests for validation, status codes, authorization, and sanitized `Reference`/public projections.
* Include negative cases: unauthorized access, missing records, invalid input, graph cycles, and cross-module boundary violations. Do not mock away the behavior under test.
* Review project references, nullable warnings, migrations, contract compatibility, secrets exposure, and documentation alongside functionality.

---

## 11. New-Feature Checklist

1. Identify the owning capability, its public operations, and any cross-module dependencies.
2. Define anemic domain models and the smallest request/response contracts; decide what each audience (`Reference`, `Read`, `Internal`, `Public`) may see.
3. Implement a focused concrete server-side service (`virtual` methods) with explicit authorization, validation, persistence, and transaction ownership.
4. Expose a thin API adapter and an injected browser API service in `Accord.Web.Core/Services`; keep UI state and server state separate.
5. Register dependencies with appropriate lifetimes and validate configuration without putting secrets in the browser.
6. Add focused unit and PostgreSQL integration tests (including negative authorization and failure cases), and update design docs if a boundary or contract changes.

---

## 12. Illustrative Code Examples

These fragments show organization, naming, and boundaries aligned with Accord's anemic model and concrete-service conventions.

### 12.1 Separate Anemic Domain Model and Sanitized API Contract

A plain domain entity lives in `Accord.Domain` with no EF or HTTP coupling:

```csharp
namespace Accord.Domain.Inventory;

public sealed class Node
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = string.Empty;
    public NodeKind NodeKind { get; set; }
    public VisibilityTier VisibilityTier { get; set; } = VisibilityTier.Restricted;
    public DateTimeOffset? DeletedAt { get; set; }
}
```

A sanitized `Reference` response contract lives in `Accord.Shared` and exposes **only** the four approved stub fields (`id`, `name`, `node_kind`, `effective_status`), hiding hostnames, IPs, security flags, and internal notes:

```csharp
namespace Accord.Shared.Inventory;

public sealed record NodeReferenceResponse(
    Guid Id,
    string Name,
    string NodeKind,
    string EffectiveStatus);
```

### 12.2 Concrete Server-Side Service (No Unnecessary 1:1 Interface)

Services are registered directly in DI as concrete classes with `virtual` methods and own authorization, querying, and persistence coordination:

```csharp
using System.Security.Claims;
using Accord.Infrastructure.Persistence;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Features.Inventory;

public class NodeReferenceService
{
    private readonly AccordDbContext _db;
    private readonly NodeAuthorizationService _auth;

    protected NodeReferenceService()
    {
        _db = null!;
        _auth = null!;
    }

    public NodeReferenceService(
        AccordDbContext db,
        NodeAuthorizationService auth)
    {
        _db = db;
        _auth = auth;
    }

    public virtual async Task<NodeReferenceResponse?> GetReferenceAsync(
        Guid nodeId,
        ClaimsPrincipal caller,
        CancellationToken cancellationToken)
    {
        if (!await _auth.CanReferenceAsync(nodeId, caller, cancellationToken))
        {
            return null;
        }

        return await _db.Nodes
            .AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => new NodeReferenceResponse(
                n.Id,
                n.Name,
                n.NodeKind.ToString(),
                "Operational")) // Derived from active node_statuses in full implementation
            .FirstOrDefaultAsync(cancellationToken);
    }
}
```

Register `NodeReferenceService` and `NodeAuthorizationService` as scoped services in `Accord.Api`'s composition root. Write services additionally own `SaveChangesAsync` and any database transaction covering both domain mutations and `dispatch_control_records`.

### 12.3 Call the API from Blazor WebAssembly

A service in `Accord.Web.Core/Services` exchanges `Accord.Shared` contracts and handles expected `404 Not Found` responses explicitly:

```csharp
using System.Net;
using System.Net.Http.Json;
using Accord.Shared.Inventory;

namespace Accord.Web.Core.Services;

public class NodeReferenceApiService
{
    private readonly HttpClient _httpClient;

    public NodeReferenceApiService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public virtual async Task<NodeReferenceResponse?> GetReferenceAsync(
        Guid nodeId,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            $"api/v1/nodes/{nodeId}/reference",
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<NodeReferenceResponse>(
            cancellationToken);
    }
}
```

Register the service with the WebAssembly host's configured API base address and, when Entra authentication is implemented, MSAL `BaseAddressAuthorizationMessageHandler`. Inject it into the component or its code-behind; the component handles loading, not-found, authorization, and error presentation explicitly.