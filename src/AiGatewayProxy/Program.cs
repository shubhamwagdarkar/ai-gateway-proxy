using AiGatewayProxy.CostTracking;
using AiGatewayProxy.Models;
using AiGatewayProxy.Providers;
using AiGatewayProxy.RateLimiting;
using AiGatewayProxy.Routing;

var builder = WebApplication.CreateBuilder(args);

// Configuration
var anthropicKey  = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")    ?? "";
var openAiKey     = Environment.GetEnvironmentVariable("OPENAI_API_KEY")        ?? "";
var azureKey      = Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY")  ?? "";
var azureEndpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT") ?? "";

// Services
builder.Services.AddHttpClient();
builder.Services.AddSingleton<ICostTracker, CostTracker>();
builder.Services.AddSingleton<IRateLimiter>(_ =>
    new SlidingWindowRateLimiter(new RateLimitConfig(60, TimeSpan.FromMinutes(1))));
builder.Services.AddSingleton<IFallbackChain>(_ => FallbackChain.Default());

builder.Services.AddSingleton<IEnumerable<ILlmProvider>>(sp =>
{
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient();
    var providers = new List<ILlmProvider>();

    if (!string.IsNullOrEmpty(anthropicKey))
        providers.Add(new AnthropicProvider(http, anthropicKey));

    if (!string.IsNullOrEmpty(openAiKey))
        providers.Add(new OpenAiProvider(http, openAiKey));

    if (!string.IsNullOrEmpty(azureKey) && !string.IsNullOrEmpty(azureEndpoint))
        providers.Add(new AzureOpenAiProvider(http, azureKey, azureEndpoint));

    return providers;
});

builder.Services.AddSingleton<GatewayRouter>();

var app = builder.Build();

// POST /v1/chat
app.MapPost("/v1/chat", async (LlmRequest request, GatewayRouter router, CancellationToken ct) =>
{
    try
    {
        var response = await router.RouteAsync(request, ct);
        return Results.Ok(response);
    }
    catch (RateLimitExceededException ex)
    {
        return Results.Problem(ex.Message, statusCode: 429);
    }
    catch (AllProvidersFailedException ex)
    {
        return Results.Problem(ex.Message, statusCode: 503);
    }
});

// GET /v1/health
app.MapGet("/v1/health", () =>
    Results.Ok(new { status = "healthy", timestamp = DateTimeOffset.UtcNow }));

// GET /v1/costs
app.MapGet("/v1/costs", (ICostTracker tracker, string? clientId, DateTimeOffset? since) =>
    Results.Ok(tracker.GetSummary(clientId, since)));

// GET /v1/rate-limit/{clientId}/{model}
app.MapGet("/v1/rate-limit/{clientId}/{model}", (string clientId, string model, IRateLimiter limiter) =>
    Results.Ok(new { clientId, model, remainingQuota = limiter.GetRemainingQuota(clientId, model) }));

app.Run();

public partial class Program { }
