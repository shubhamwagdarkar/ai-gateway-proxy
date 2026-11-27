# Architecture Decision Records — ai-gateway-proxy

---

## ADR-001: `ILlmProvider` Interface for All Providers

**Decision:** Define `ILlmProvider` with `ProviderName`, `SupportedModels`, `SupportsModel(model)`, and `CompleteAsync(request, model)`. All three provider implementations must satisfy this contract.

**Options considered:**
- A. Strategy pattern with provider-specific base class
- B. `ILlmProvider` interface (chosen)
- C. Record types with `switch` dispatch in the router

**Rationale:** Option B keeps the router free of provider-specific knowledge. Adding a new provider is a single-file change that implements the interface — no router changes. Option A adds coupling via inheritance. Option C makes the router a switch statement that grows with every new provider.

**Trade-off:** Each provider must duplicate some HTTP boilerplate. Acceptable at this scale.

---

## ADR-002: Injectable Clock in `SlidingWindowRateLimiter`

**Decision:** Accept `Func<DateTime>? clock` in the constructor, defaulting to `() => DateTime.UtcNow`.

**Options considered:**
- A. `DateTime.UtcNow` hardcoded — untestable window expiry
- B. `ISystemClock` abstraction (ASP.NET Core pattern)
- C. `Func<DateTime>` parameter (chosen)

**Rationale:** Option C is the simplest injection point that eliminates all clock-dependent test flakiness. Option B requires a full interface and DI setup for a one-line need. Option A forces `Thread.Sleep` or `Task.Delay` in tests — slow and unreliable.

---

## ADR-003: `ConcurrentBag<CostRecord>` for Cost Storage

**Decision:** Store cost records in a `ConcurrentBag<CostRecord>` (append-only, thread-safe).

**Options considered:**
- A. `List<CostRecord>` with `lock` on every read/write
- B. `ConcurrentBag<T>` (chosen)
- C. Channel<T> + background consumer

**Rationale:** Cost records are append-only — there is no mutation or removal. `ConcurrentBag` is the right fit: lock-free append, safe for concurrent reads when enumerated via LINQ. Option A is correct but verbose. Option C is over-engineered for in-memory storage.

**Trade-off:** `ConcurrentBag` enumeration is snapshot-at-time, not strictly ordered. Acceptable because cost summaries are aggregations, not ordered logs.

---

## ADR-004: Fallback Chain as Priority-Ordered List

**Decision:** `FallbackChain` holds a `List<FallbackEntry>` sorted by `Priority`. `GetFallbacks(primaryProvider, primaryModel)` excludes the primary and returns remaining entries in order.

**Options considered:**
- A. Hard-coded fallback logic in `GatewayRouter`
- B. Priority-ordered `IFallbackChain` (chosen)
- C. Per-client fallback configurations

**Rationale:** Option B makes the fallback strategy injectable and testable independently of the router. Option A bakes knowledge of specific providers into routing logic — violates SRP. Option C is premature for V1; can be layered on top of Option B later by injecting a client-aware chain.

---

## ADR-005: `ProviderResponse` Record vs Exceptions for Provider Errors

**Decision:** `ILlmProvider.CompleteAsync` returns a `ProviderResponse` with `Success: false` and an `ErrorMessage` rather than throwing an exception on API errors.

**Options considered:**
- A. Throw `ProviderException` on failure
- B. Return `ProviderResponse(Success: false)` (chosen)

**Rationale:** Option B makes the fallback loop in `GatewayRouter` straightforward — no try/catch needed per provider, just check `resp.Success`. Option A means the router needs exception handling for each provider call, and exception-driven control flow is harder to reason about and test.

The router still throws `AllProvidersFailedException` when the entire chain is exhausted, which is a genuine exceptional condition (no caller path forward).

---

## ADR-006: Minimal API over Controllers

**Decision:** Use ASP.NET Core Minimal API (not MVC controllers) for the four HTTP endpoints.

**Options considered:**
- A. MVC Controller classes
- B. Minimal API route handlers in `Program.cs` (chosen)

**Rationale:** Four endpoints with no shared middleware need. Minimal API produces less boilerplate and keeps the entry point readable. The DI setup and route declarations are all visible in one file. If this grows to 20+ endpoints, migration to controllers is straightforward.
