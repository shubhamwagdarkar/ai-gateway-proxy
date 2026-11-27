namespace AiGatewayProxy.Models;

public record LlmResponse(
    string RequestId,
    string Content,
    string Model,
    string Provider,
    int InputTokens,
    int OutputTokens,
    long LatencyMs,
    decimal CostUsd,
    bool WasFallback,
    int AttemptCount
);
