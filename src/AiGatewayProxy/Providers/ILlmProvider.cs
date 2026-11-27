using AiGatewayProxy.Models;

namespace AiGatewayProxy.Providers;

public interface ILlmProvider
{
    string ProviderName { get; }
    IReadOnlyList<string> SupportedModels { get; }
    bool SupportsModel(string model);
    Task<ProviderResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct = default);
}

public record ProviderResponse(
    string Content,
    int InputTokens,
    int OutputTokens,
    bool Success,
    string? ErrorMessage = null
);
