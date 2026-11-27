# Product Requirements Document — ai-gateway-proxy

**Author:** Shubham Wagdarkar
**Date:** 2026-11-27
**Status:** Shipped (Week 27/42)

---

## Problem Statement

Enterprise teams deploying LLMs face three operational problems today:

1. **Provider lock-in** — Code is written directly against one provider's SDK. When that provider has an outage, everything breaks. Switching providers requires a rewrite.
2. **Invisible costs** — LLM API spend is tracked only in monthly invoices. Teams cannot answer "which service is burning budget?" in real time.
3. **No rate governance** — Without a centralized layer, individual services can saturate API quotas and trigger 429s across the entire org.

A routing proxy layer solves all three without changing any downstream service code.

---

## Target Users

| Persona | Pain Point |
|---------|-----------|
| Platform Engineer | Building AI-powered features that must stay up during provider outages |
| FinOps / Cost Owner | LLM spend is a black box until the monthly bill arrives |
| AI PM | Cannot enforce cost budgets or usage policies across product teams |
| SRE | No single place to observe LLM API health, latency, and error rates |

---

## Goals & Success Metrics

| Goal | Metric | Target |
|------|--------|--------|
| Provider resilience | % requests that succeed despite primary provider failure | > 95% with fallback enabled |
| Cost visibility | Time to answer "what did client X spend this week?" | < 1 API call, real-time |
| Rate governance | 429 responses from upstream providers | 0 (rate limit enforced at gateway) |
| Routing latency overhead | Added P95 latency vs direct provider call | < 5ms |

---

## Feature Requirements

### FR-1: Multi-Provider Routing
- Support Anthropic (Claude), OpenAI (GPT), and Azure OpenAI as registered providers
- Route each request to a preferred provider + model specified by the caller
- Skip providers that do not support the requested model

### FR-2: Automatic Model Fallback
- When the preferred provider fails (any non-success response), try the next entry in a configurable fallback chain
- Return `wasFallback: true` and `attemptCount: N` in the response so callers can observe fallback events
- Fallback can be disabled per-request via `fallbackEnabled: false`

### FR-3: Cost Tracking
- Compute request cost from token counts using per-model pricing (input + output, USD per 1M tokens)
- Persist cost records in memory, queryable by `clientId` and time window
- Expose `GET /v1/costs` for real-time cost summaries grouped by model and provider
- Support `IsOverBudget(clientId, budgetUsd)` for enforcement hooks

### FR-4: Sliding Window Rate Limiting
- Enforce per-`clientId` per-`model` request quotas over a configurable time window
- Default: 60 requests per 60-second window
- Block requests that exceed quota with HTTP 429 before any provider is called
- Expose `GET /v1/rate-limit/{clientId}/{model}` to show remaining quota

### FR-5: REST API
- `POST /v1/chat` — primary routing endpoint
- `GET /v1/health` — liveness probe for load balancers
- `GET /v1/costs` — cost summary with optional filters
- `GET /v1/rate-limit/{clientId}/{model}` — quota inspection

---

## Non-Functional Requirements

| NFR | Requirement |
|-----|-------------|
| Testability | All routing, rate limiting, and cost logic must be unit-testable without real HTTP calls or clock mocking via patching |
| Thread safety | CostTracker and RateLimiter must be safe for concurrent requests |
| Extensibility | Adding a new provider requires implementing `ILlmProvider` only — no changes to routing logic |
| Configurability | Fallback chain, rate limit config, and pricing are all injectable / replaceable |

---

## Out of Scope

- Persistent cost storage (database) — in-memory only for this version
- Authentication / API key management for callers
- Streaming responses (chunked SSE)
- Request/response logging to external systems
- Dynamic fallback chain updates at runtime

---

## Open Questions

1. Should rate limits be per-model, per-provider, or both? (Current: per clientId+model)
2. What is the right budget enforcement action — block requests or just alert?
3. Should the fallback chain be configurable per-client, or is a global chain sufficient?
