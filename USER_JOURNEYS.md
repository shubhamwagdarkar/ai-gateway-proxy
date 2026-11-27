# User Journeys — ai-gateway-proxy

---

## Journey 1: First Request Through the Gateway

**Persona:** Alex, platform engineer at an AIOps company
**Goal:** Route an incident classification request through the gateway instead of calling Anthropic directly

### Steps

1. Alex deploys the gateway with `ANTHROPIC_API_KEY` set in environment
2. Alex sends `POST /v1/chat` with `preferredProvider: "anthropic"`, `preferredModel: "claude-sonnet-4-6"`
3. Gateway checks rate limit — quota is fresh, allows the request
4. Gateway finds the Anthropic provider, confirms it supports `claude-sonnet-4-6`
5. Gateway calls Anthropic's Messages API and receives a response
6. Gateway computes cost: `(142 input + 87 output tokens) → $0.0000426` using sonnet pricing
7. Gateway records the cost record under `clientId: "incident-classifier"`
8. Gateway returns unified `LlmResponse` with `wasFallback: false`, `attemptCount: 1`, `costUsd: 0.0000426`

**Outcome:** Alex's service receives a provider-agnostic response. The calling code has no Anthropic SDK dependency.

**Decision point:** If Anthropic key is missing at startup, the provider is excluded and the request falls through to the fallback chain immediately.

---

## Journey 2: Provider Outage — Automatic Fallback

**Persona:** Priya, SRE on call during an Anthropic partial outage
**Goal:** Ensure the incident responder keeps working during the outage

### Steps

1. Anthropic API starts returning 503 errors
2. A request arrives: `preferredProvider: "anthropic"`, `preferredModel: "claude-sonnet-4-6"`, `fallbackEnabled: true`
3. Gateway checks rate limit — allowed
4. Gateway calls Anthropic — receives `ProviderResponse(Success: false, ErrorMessage: "HTTP 503: ...")`
5. `FallbackEnabled` is `true` → walk the fallback chain
6. Chain entry 1 (anthropic/claude-haiku-4-5) is tried — also fails (same outage)
7. Chain entry 2 (openai/gpt-4o-mini) is tried — succeeds
8. Gateway returns response with `wasFallback: true`, `attemptCount: 3`, `provider: "openai"`, `model: "gpt-4o-mini"`

**Outcome:** Priya's alert fires showing elevated `wasFallback` rate — she knows Anthropic is degraded. Service stays up with zero downtime.

**Error path:** If all providers fail, gateway returns HTTP 503 with `AllProvidersFailedException` message listing each failure.

---

## Journey 3: FinOps Budget Enforcement

**Persona:** Dana, FinOps lead tracking AI spend
**Goal:** Check whether the incident-classifier service is over its weekly $50 budget

### Steps

1. Dana calls `GET /v1/costs?clientId=incident-classifier&since=2026-11-24T00:00:00Z`
2. Gateway queries `CostTracker.GetSummary("incident-classifier", since: Monday)`
3. Response returns: `totalRequests: 1247`, `totalCostUsd: 48.21`, `byModel: { "claude-sonnet-4-6": 42.10, "gpt-4o-mini": 6.11 }`, `byProvider: { "anthropic": 42.10, "openai": 6.11 }`
4. Dana sees spend is $48.21 — approaching the $50 limit
5. Dana calls `IsOverBudget("incident-classifier", 50.00)` via the API — returns `false`
6. Dana sets up a check: if `IsOverBudget` returns `true`, downgrade model preference to `gpt-4o-mini`

**Outcome:** Dana has real-time cost visibility without waiting for the monthly invoice. The gateway's cost data drives a live budget gate.

**Decision point:** `since` filter allows daily, weekly, or rolling windows — Dana doesn't need separate databases.

---

## Journey 4: Local Development Without Provider Keys

**Persona:** Jordan, backend engineer writing a new feature locally
**Goal:** Run the gateway locally and test routing logic without real API keys

### Steps

1. Jordan clones the repo, runs `dotnet run --project src/AiGatewayProxy`
2. No provider keys set → no providers registered → gateway starts with empty provider list
3. Jordan sends `POST /v1/chat` — gateway attempts to route, finds no matching provider
4. All entries in fallback chain are skipped (no registered providers)
5. Gateway throws `AllProvidersFailedException` → returns HTTP 503
6. Jordan sees expected behavior: gateway is up, routing logic runs, error response is properly structured
7. For unit tests: Jordan mocks `ILlmProvider` with NSubstitute — no keys needed

**Outcome:** Jordan can develop and run all 99 unit tests locally with zero provider credentials. The gateway only needs keys for live traffic.

**Error path:** `GET /v1/health` still returns 200 — the service is healthy even with no providers configured. This separates liveness (is the process up?) from readiness (can it serve LLM traffic?).
