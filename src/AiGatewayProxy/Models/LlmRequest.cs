namespace AiGatewayProxy.Models;

public record LlmRequest(
    string RequestId,
    string ClientId,
    List<Message> Messages,
    string PreferredModel = "claude-sonnet-4-6",
    string PreferredProvider = "anthropic",
    int MaxTokens = 1024,
    double Temperature = 0.7,
    bool FallbackEnabled = true,
    decimal? CostLimitUsd = null
);

public record Message(string Role, string Content);
