using System.Diagnostics;
using AiGatewayProxy.CostTracking;
using AiGatewayProxy.Models;
using AiGatewayProxy.Providers;
using AiGatewayProxy.RateLimiting;

namespace AiGatewayProxy.Routing;

public class GatewayRouter
{
    private readonly IReadOnlyList<ILlmProvider> _providers;
    private readonly IRateLimiter _rateLimiter;
    private readonly ICostTracker _costTracker;
    private readonly IFallbackChain _fallbackChain;

    public GatewayRouter(
        IEnumerable<ILlmProvider> providers,
        IRateLimiter rateLimiter,
        ICostTracker costTracker,
        IFallbackChain fallbackChain)
    {
        _providers = providers.ToList();
        _rateLimiter = rateLimiter;
        _costTracker = costTracker;
        _fallbackChain = fallbackChain;
    }

    public async Task<LlmResponse> RouteAsync(LlmRequest request, CancellationToken ct = default)
    {
        if (!_rateLimiter.IsAllowed(request.ClientId, request.PreferredModel))
            throw new RateLimitExceededException(request.ClientId, request.PreferredModel);

        var sw = Stopwatch.StartNew();
        var attempts = new List<(string Provider, string Model, ProviderResponse Response)>();

        // Try preferred provider + model first
        var preferred = FindProvider(request.PreferredProvider);
        if (preferred != null && preferred.SupportsModel(request.PreferredModel))
        {
            var resp = await preferred.CompleteAsync(request, request.PreferredModel, ct);
            attempts.Add((request.PreferredProvider, request.PreferredModel, resp));

            if (resp.Success)
                return BuildResponse(request, preferred.ProviderName, request.PreferredModel, resp, sw.ElapsedMilliseconds, wasFallback: false, attemptCount: attempts.Count);
        }

        if (!request.FallbackEnabled)
            throw new AllProvidersFailedException(request.RequestId, CollectErrors(attempts));

        // Walk fallback chain
        foreach (var entry in _fallbackChain.GetFallbacks(request.PreferredProvider, request.PreferredModel))
        {
            var provider = FindProvider(entry.Provider);
            if (provider == null || !provider.SupportsModel(entry.Model))
                continue;

            var resp = await provider.CompleteAsync(request, entry.Model, ct);
            attempts.Add((entry.Provider, entry.Model, resp));

            if (resp.Success)
                return BuildResponse(request, provider.ProviderName, entry.Model, resp, sw.ElapsedMilliseconds, wasFallback: true, attemptCount: attempts.Count);
        }

        throw new AllProvidersFailedException(request.RequestId, CollectErrors(attempts));
    }

    private LlmResponse BuildResponse(
        LlmRequest request,
        string provider,
        string model,
        ProviderResponse provResp,
        long latencyMs,
        bool wasFallback,
        int attemptCount)
    {
        var cost = ModelPricing.ComputeCost(model, provResp.InputTokens, provResp.OutputTokens);

        var record = new CostRecord(
            RequestId: request.RequestId,
            ClientId: request.ClientId,
            Provider: provider,
            Model: model,
            InputTokens: provResp.InputTokens,
            OutputTokens: provResp.OutputTokens,
            CostUsd: cost,
            Timestamp: DateTimeOffset.UtcNow);

        _costTracker.Record(record);

        return new LlmResponse(
            RequestId: request.RequestId,
            Content: provResp.Content,
            Model: model,
            Provider: provider,
            InputTokens: provResp.InputTokens,
            OutputTokens: provResp.OutputTokens,
            LatencyMs: latencyMs,
            CostUsd: cost,
            WasFallback: wasFallback,
            AttemptCount: attemptCount);
    }

    private ILlmProvider? FindProvider(string name) =>
        _providers.FirstOrDefault(p => p.ProviderName == name);

    private static List<string> CollectErrors(List<(string Provider, string Model, ProviderResponse Response)> attempts) =>
        attempts.Select(a => $"{a.Provider}/{a.Model}: {a.Response.ErrorMessage}").ToList();
}

public class RateLimitExceededException : Exception
{
    public RateLimitExceededException(string clientId, string model)
        : base($"Rate limit exceeded for client '{clientId}' on model '{model}'") { }
}

public class AllProvidersFailedException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public AllProvidersFailedException(string requestId, List<string> errors)
        : base($"All providers failed for request '{requestId}': {string.Join("; ", errors)}")
    {
        Errors = errors;
    }
}
