# ai-gateway-proxy

**Week 27/42** — A production-patterned LLM routing proxy in C# .NET that sits in front of multiple AI providers (Anthropic, OpenAI, Azure OpenAI) and handles intelligent routing, automatic model fallback, cost tracking, and rate limiting.

Built to demonstrate enterprise AI infrastructure patterns used by teams deploying LLMs at scale.

---

## What It Does

```
Client Request
      │
      ▼
┌─────────────────┐
│  Rate Limiter   │  ← Sliding window, per client+model
└────────┬────────┘
         │ allowed
         ▼
┌─────────────────┐
│ Gateway Router  │
│  ┌───────────┐  │  1. Try preferred provider/model
│  │ Anthropic │  │  2. On failure → walk fallback chain
│  │  OpenAI   │  │  3. Record cost to CostTracker
│  │  Azure    │  │  4. Return LlmResponse with metadata
│  └───────────┘  │
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│  Cost Tracker   │  ← In-memory, queryable by client + window
└─────────────────┘
```

---

## Features

- **Multi-provider routing** — Anthropic Claude, OpenAI GPT, Azure OpenAI behind a single POST endpoint
- **Automatic fallback** — configurable priority chain (e.g., sonnet → haiku → gpt-4o-mini); `WasFallback` flag on every response
- **Cost tracking** — per-request USD cost computed from real token counts; queryable summaries by client and time window
- **Rate limiting** — sliding window, per client + model; injectable clock for deterministic testing
- **REST API** — minimal ASP.NET Core endpoints: `/v1/chat`, `/v1/health`, `/v1/costs`, `/v1/rate-limit/{clientId}/{model}`

---

## Project Structure

```
ai-gateway-proxy/
├── src/AiGatewayProxy/
│   ├── Models/           # LlmRequest, LlmResponse, CostRecord, RouteResult
│   ├── Providers/        # ILlmProvider + AnthropicProvider, OpenAiProvider, AzureOpenAiProvider
│   ├── Routing/          # GatewayRouter, FallbackChain
│   ├── RateLimiting/     # SlidingWindowRateLimiter, RateLimitConfig
│   ├── CostTracking/     # CostTracker, ModelPricing (6 models)
│   └── Program.cs        # Minimal API, DI wiring
├── tests/AiGatewayProxy.Tests/
│   ├── ModelTests.cs         (19 tests)
│   ├── GatewayRouterTests.cs (18 tests)
│   ├── RateLimiterTests.cs   (14 tests)
│   ├── CostTrackerTests.cs   (17 tests)
│   ├── FallbackChainTests.cs (11 tests)
│   └── ProviderTests.cs      (20 tests)
├── PRD.md
├── ADR.md
├── USER_STORIES.md
└── USER_JOURNEYS.md
```

---

## Quickstart

```bash
# Clone and build
git clone https://github.com/shubhamwagdarkar/ai-gateway-proxy
cd ai-gateway-proxy
dotnet build

# Set provider keys (only the ones you have)
export ANTHROPIC_API_KEY=sk-ant-...
export OPENAI_API_KEY=sk-...

# Run
dotnet run --project src/AiGatewayProxy

# Send a request
curl -X POST http://localhost:5000/v1/chat \
  -H "Content-Type: application/json" \
  -d '{
    "requestId": "r1",
    "clientId": "my-app",
    "messages": [{"role": "user", "content": "Hello!"}],
    "preferredModel": "claude-sonnet-4-6",
    "preferredProvider": "anthropic",
    "fallbackEnabled": true
  }'
```

---

## API Reference

### `POST /v1/chat`

**Request:**
```json
{
  "requestId": "req-abc123",
  "clientId": "my-service",
  "messages": [{"role": "user", "content": "Summarize this incident."}],
  "preferredModel": "claude-sonnet-4-6",
  "preferredProvider": "anthropic",
  "maxTokens": 1024,
  "temperature": 0.7,
  "fallbackEnabled": true
}
```

**Response:**
```json
{
  "requestId": "req-abc123",
  "content": "The incident was caused by...",
  "model": "claude-haiku-4-5",
  "provider": "anthropic",
  "inputTokens": 142,
  "outputTokens": 87,
  "latencyMs": 312,
  "costUsd": 0.000463,
  "wasFallback": true,
  "attemptCount": 2
}
```

### `GET /v1/costs?clientId=my-service&since=2026-11-01T00:00:00Z`

Returns cost summary for a client, optionally filtered by time window.

### `GET /v1/rate-limit/{clientId}/{model}`

Returns remaining quota for a client+model combination.

### `GET /v1/health`

Liveness check.

---

## Default Fallback Chain

| Priority | Provider  | Model               |
|----------|-----------|---------------------|
| 1        | Anthropic | claude-sonnet-4-6   |
| 2        | Anthropic | claude-haiku-4-5    |
| 3        | OpenAI    | gpt-4o-mini         |

The chain excludes the primary (preferred) provider+model and walks remaining entries in priority order.

---

## Model Pricing (USD per 1M tokens)

| Model               | Input   | Output  |
|---------------------|---------|---------|
| claude-opus-4-6     | $15.00  | $75.00  |
| claude-sonnet-4-6   | $3.00   | $15.00  |
| claude-haiku-4-5    | $0.80   | $4.00   |
| gpt-4o              | $5.00   | $15.00  |
| gpt-4o-mini         | $0.15   | $0.60   |
| gpt-4-turbo         | $10.00  | $30.00  |

---

## Running Tests

```bash
dotnet test
# Passed! — 99/99 tests
```

Test coverage: routing logic, fallback chain, sliding window rate limiting, cost aggregation, provider model contracts.

---

## Environment Variables

| Variable                | Required | Purpose                        |
|-------------------------|----------|--------------------------------|
| `ANTHROPIC_API_KEY`     | Optional | Enables Anthropic provider     |
| `OPENAI_API_KEY`        | Optional | Enables OpenAI provider        |
| `AZURE_OPENAI_API_KEY`  | Optional | Enables Azure OpenAI provider  |
| `AZURE_OPENAI_ENDPOINT` | Optional | Azure OpenAI resource endpoint |

At least one provider key is needed to handle live traffic. Providers with missing keys are silently excluded.

---

## What I Learned

Designing the fallback chain as a priority-ordered list injected into the router (rather than hard-coded logic) made the entire routing path unit-testable without real HTTP calls. The sliding window rate limiter's injectable clock — a simple `Func<DateTime>` — eliminated time-dependent flakiness from tests entirely. The pattern generalizes to any component that needs deterministic behavior around time.

---

## Tech Stack

C# · .NET 10 · ASP.NET Core Minimal API · Polly · xUnit · NSubstitute · FluentAssertions
