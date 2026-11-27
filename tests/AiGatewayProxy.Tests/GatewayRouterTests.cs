using AiGatewayProxy.CostTracking;
using AiGatewayProxy.Models;
using AiGatewayProxy.Providers;
using AiGatewayProxy.RateLimiting;
using AiGatewayProxy.Routing;
using FluentAssertions;
using NSubstitute;

namespace AiGatewayProxy.Tests;

public class GatewayRouterTests
{
    private static LlmRequest MakeRequest(
        string provider = "anthropic",
        string model = "claude-sonnet-4-6",
        bool fallback = true) =>
        new("req-1", "client-1", [new Message("user", "hi")],
            PreferredModel: model,
            PreferredProvider: provider,
            FallbackEnabled: fallback);

    private static ILlmProvider MakeProvider(string name, string[] models, bool succeeds = true, string content = "ok")
    {
        var p = Substitute.For<ILlmProvider>();
        p.ProviderName.Returns(name);
        p.SupportedModels.Returns(models);
        p.SupportsModel(Arg.Any<string>()).Returns(ci => models.Contains((string)ci[0]));
        p.CompleteAsync(Arg.Any<LlmRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(succeeds
                ? new ProviderResponse(content, 100, 50, true)
                : new ProviderResponse("", 0, 0, false, "provider error")));
        return p;
    }

    private static (GatewayRouter router, IRateLimiter rateLimiter, ICostTracker costTracker)
        BuildRouter(IEnumerable<ILlmProvider> providers, IFallbackChain? fallbackChain = null)
    {
        var rateLimiter = Substitute.For<IRateLimiter>();
        rateLimiter.IsAllowed(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        var costTracker = Substitute.For<ICostTracker>();

        fallbackChain ??= new FallbackChain(Array.Empty<FallbackEntry>());

        var router = new GatewayRouter(providers, rateLimiter, costTracker, fallbackChain);
        return (router, rateLimiter, costTracker);
    }

    [Fact]
    public async Task RouteAsync_PreferredProviderSucceeds_ReturnsResponse()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"], content: "hello");
        var (router, _, _) = BuildRouter([provider]);

        var response = await router.RouteAsync(MakeRequest());

        response.Content.Should().Be("hello");
        response.Provider.Should().Be("anthropic");
        response.Model.Should().Be("claude-sonnet-4-6");
    }

    [Fact]
    public async Task RouteAsync_SetsWasFallbackFalse_WhenPrimarySucceeds()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"]);
        var (router, _, _) = BuildRouter([provider]);

        var response = await router.RouteAsync(MakeRequest());
        response.WasFallback.Should().BeFalse();
        response.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task RouteAsync_RecordsCost_AfterSuccess()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"]);
        var (router, _, costTracker) = BuildRouter([provider]);

        await router.RouteAsync(MakeRequest());

        costTracker.Received(1).Record(Arg.Any<CostRecord>());
    }

    [Fact]
    public async Task RouteAsync_CostUsdIsComputed_FromTokens()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"]);
        var (router, _, costTracker) = BuildRouter([provider]);

        var response = await router.RouteAsync(MakeRequest());
        response.CostUsd.Should().BeGreaterThan(0m);
    }

    [Fact]
    public async Task RouteAsync_ChecksRateLimit_BeforeRouting()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"]);
        var rateLimiter = Substitute.For<IRateLimiter>();
        rateLimiter.IsAllowed(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        var router = new GatewayRouter([provider], rateLimiter, Substitute.For<ICostTracker>(),
            new FallbackChain(Array.Empty<FallbackEntry>()));

        var act = () => router.RouteAsync(MakeRequest());
        await act.Should().ThrowAsync<RateLimitExceededException>();
    }

    [Fact]
    public async Task RouteAsync_RateLimited_DoesNotCallProvider()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"]);
        var rateLimiter = Substitute.For<IRateLimiter>();
        rateLimiter.IsAllowed(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        var router = new GatewayRouter([provider], rateLimiter, Substitute.For<ICostTracker>(),
            new FallbackChain(Array.Empty<FallbackEntry>()));

        try { await router.RouteAsync(MakeRequest()); } catch { }

        await provider.DidNotReceive().CompleteAsync(Arg.Any<LlmRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteAsync_PrimaryFails_UsesFallback()
    {
        var primary  = MakeProvider("anthropic", ["claude-sonnet-4-6"], succeeds: false);
        var fallback = MakeProvider("openai",    ["gpt-4o-mini"],       succeeds: true, content: "fallback-content");

        var chain = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([primary, fallback], chain);

        var response = await router.RouteAsync(MakeRequest());

        response.Content.Should().Be("fallback-content");
        response.Provider.Should().Be("openai");
        response.WasFallback.Should().BeTrue();
    }

    [Fact]
    public async Task RouteAsync_PrimaryFails_AttemptCountIncremented()
    {
        var primary  = MakeProvider("anthropic", ["claude-sonnet-4-6"], succeeds: false);
        var fallback = MakeProvider("openai",    ["gpt-4o-mini"],       succeeds: true);

        var chain = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([primary, fallback], chain);

        var response = await router.RouteAsync(MakeRequest());
        response.AttemptCount.Should().Be(2);
    }

    [Fact]
    public async Task RouteAsync_FallbackDisabled_ThrowsWhenPrimaryFails()
    {
        var primary = MakeProvider("anthropic", ["claude-sonnet-4-6"], succeeds: false);
        var chain   = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([primary], chain);

        var act = () => router.RouteAsync(MakeRequest(fallback: false));
        await act.Should().ThrowAsync<AllProvidersFailedException>();
    }

    [Fact]
    public async Task RouteAsync_AllProvidersFail_ThrowsAllProvidersFailed()
    {
        var primary  = MakeProvider("anthropic", ["claude-sonnet-4-6"], succeeds: false);
        var fallback = MakeProvider("openai",    ["gpt-4o-mini"],       succeeds: false);

        var chain = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([primary, fallback], chain);

        var act = () => router.RouteAsync(MakeRequest());
        await act.Should().ThrowAsync<AllProvidersFailedException>();
    }

    [Fact]
    public async Task RouteAsync_AllProvidersFail_ErrorsListNonEmpty()
    {
        var primary  = MakeProvider("anthropic", ["claude-sonnet-4-6"], succeeds: false);
        var fallback = MakeProvider("openai",    ["gpt-4o-mini"],       succeeds: false);
        var chain = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([primary, fallback], chain);

        var ex = await Assert.ThrowsAsync<AllProvidersFailedException>(() => router.RouteAsync(MakeRequest()));
        ex.Errors.Should().NotBeEmpty();
    }

    [Fact]
    public async Task RouteAsync_UnknownProvider_SkipsToFallback()
    {
        var fallback = MakeProvider("openai", ["gpt-4o-mini"], succeeds: true, content: "fallback");
        var chain = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([fallback], chain);

        // No "anthropic" provider registered → should fall through to openai
        var response = await router.RouteAsync(MakeRequest("anthropic", "claude-sonnet-4-6"));
        response.Provider.Should().Be("openai");
        response.WasFallback.Should().BeTrue();
    }

    [Fact]
    public async Task RouteAsync_ProviderDoesNotSupportModel_SkipsToFallback()
    {
        var provider = MakeProvider("anthropic", ["claude-haiku-4-5"]); // doesn't support sonnet
        var fallback = MakeProvider("openai", ["gpt-4o-mini"], succeeds: true, content: "skip");
        var chain = new FallbackChain(new[] { new FallbackEntry("openai", "gpt-4o-mini", 1) });
        var (router, _, _) = BuildRouter([provider, fallback], chain);

        var response = await router.RouteAsync(MakeRequest("anthropic", "claude-sonnet-4-6"));
        response.Provider.Should().Be("openai");
    }

    [Fact]
    public async Task RouteAsync_FallbackAlsoSkipsWhenNotFound()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"], succeeds: false);
        var chain = new FallbackChain(new[]
        {
            new FallbackEntry("unknown-provider", "unknown-model", 1),
        });
        var (router, _, _) = BuildRouter([provider], chain);

        var act = () => router.RouteAsync(MakeRequest());
        await act.Should().ThrowAsync<AllProvidersFailedException>();
    }

    [Fact]
    public void RateLimitExceededException_MessageContainsClientAndModel()
    {
        var ex = new RateLimitExceededException("my-client", "gpt-4o");
        ex.Message.Should().Contain("my-client");
        ex.Message.Should().Contain("gpt-4o");
    }

    [Fact]
    public void AllProvidersFailedException_ErrorsAccessible()
    {
        var ex = new AllProvidersFailedException("req-1", ["anthropic/claude-sonnet-4-6: timeout"]);
        ex.Errors.Should().HaveCount(1);
        ex.Errors[0].Should().Contain("timeout");
    }

    [Fact]
    public async Task RouteAsync_RecordsLatencyMs()
    {
        var provider = MakeProvider("anthropic", ["claude-sonnet-4-6"]);
        var (router, _, _) = BuildRouter([provider]);

        var response = await router.RouteAsync(MakeRequest());
        response.LatencyMs.Should().BeGreaterThanOrEqualTo(0);
    }
}
