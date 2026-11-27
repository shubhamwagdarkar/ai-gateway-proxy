# User Stories — ai-gateway-proxy

---

## US-001: Route LLM Requests Through the Gateway

**As a** platform engineer,
**I want to** send all LLM requests through a single POST endpoint,
**So that** my application code is decoupled from any specific provider SDK.

**Acceptance criteria:**
- `POST /v1/chat` accepts a request with `preferredProvider` and `preferredModel`
- The gateway routes to the correct provider and returns a unified `LlmResponse`
- Adding or removing a provider requires no changes to the calling service

---

## US-002: Automatic Fallback on Provider Failure

**As a** platform engineer,
**I want to** configure a fallback chain of provider + model pairs,
**So that** my service continues to function when the primary LLM provider has an outage.

**Acceptance criteria:**
- When the primary provider returns an error, the gateway tries the next entry in the fallback chain
- The response includes `wasFallback: true` and `attemptCount: N` so I can observe fallback events
- Fallback can be disabled per-request with `"fallbackEnabled": false`

---

## US-003: Track LLM Spend in Real Time

**As a** FinOps owner,
**I want to** query how much each service has spent on LLM calls this week,
**So that** I can enforce cost budgets before the monthly invoice arrives.

**Acceptance criteria:**
- `GET /v1/costs?clientId=my-service&since=2026-11-01T00:00:00Z` returns total spend and breakdown by model and provider
- Cost is computed from actual token counts using published pricing (not estimates)
- Results are available immediately after each request completes

---

## US-004: Enforce Per-Client Rate Limits

**As a** platform engineer,
**I want to** limit how many LLM requests each client can make per minute per model,
**So that** a runaway service cannot exhaust our shared provider quota.

**Acceptance criteria:**
- Requests exceeding the configured quota return HTTP 429 before any provider is called
- `GET /v1/rate-limit/{clientId}/{model}` shows remaining quota in the current window
- Rate limits are independent per `clientId + model` combination
- Quota resets correctly after the window expires (sliding, not fixed)

---

## US-005: Inspect Remaining Quota Before Sending

**As a** developer,
**I want to** check how many requests I have left in the current window,
**So that** I can pace my calls and avoid 429 errors during batch operations.

**Acceptance criteria:**
- `GET /v1/rate-limit/{clientId}/{model}` returns `remainingQuota` as an integer
- Returns the full quota when no requests have been made in the current window
- Quota decrements correctly as requests are made

---

## US-006: Deploy the Gateway as a Standalone Service

**As a** DevOps engineer,
**I want to** run the gateway with environment variables for provider keys,
**So that** I can deploy it in any environment without code changes.

**Acceptance criteria:**
- `ANTHROPIC_API_KEY`, `OPENAI_API_KEY`, `AZURE_OPENAI_API_KEY`, `AZURE_OPENAI_ENDPOINT` are read from environment
- Providers with missing keys are silently excluded (no crash)
- `GET /v1/health` returns 200 for load balancer health checks

---

## US-007: Add a New LLM Provider Without Touching the Router

**As a** platform engineer,
**I want to** add a new LLM provider by implementing a single interface,
**So that** the routing, fallback, and cost tracking logic does not need to change.

**Acceptance criteria:**
- Implementing `ILlmProvider` with `ProviderName`, `SupportedModels`, `SupportsModel()`, and `CompleteAsync()` is sufficient
- Registering the new provider in `Program.cs` DI wiring makes it available for routing
- No changes required in `GatewayRouter`, `FallbackChain`, or `CostTracker`
