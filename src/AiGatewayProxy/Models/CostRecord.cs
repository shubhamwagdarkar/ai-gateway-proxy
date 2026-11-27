namespace AiGatewayProxy.Models;

public record CostRecord(
    string RequestId,
    string ClientId,
    string Provider,
    string Model,
    int InputTokens,
    int OutputTokens,
    decimal CostUsd,
    DateTimeOffset Timestamp
);

public record CostSummary(
    int TotalRequests,
    decimal TotalCostUsd,
    long TotalInputTokens,
    long TotalOutputTokens,
    Dictionary<string, decimal> ByModel,
    Dictionary<string, decimal> ByProvider
);
