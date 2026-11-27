using AiGatewayProxy.Routing;
using FluentAssertions;

namespace AiGatewayProxy.Tests;

public class FallbackChainTests
{
    [Fact]
    public void Default_Chain_HasThreeEntries()
    {
        var chain = FallbackChain.Default();
        // 3 entries total; primary excluded from fallback, so at most 2 returned
        chain.GetFallbacks("other-provider", "other-model").Should().HaveCount(3);
    }

    [Fact]
    public void GetFallbacks_ExcludesPrimaryEntry()
    {
        var chain = FallbackChain.Default();
        var fallbacks = chain.GetFallbacks("anthropic", "claude-sonnet-4-6");
        fallbacks.Should().NotContain(e => e.Provider == "anthropic" && e.Model == "claude-sonnet-4-6");
    }

    [Fact]
    public void GetFallbacks_ReturnedInPriorityOrder()
    {
        var entries = new[]
        {
            new FallbackEntry("p3", "m3", 3),
            new FallbackEntry("p1", "m1", 1),
            new FallbackEntry("p2", "m2", 2),
        };
        var chain = new FallbackChain(entries);
        var fallbacks = chain.GetFallbacks("none", "none");

        fallbacks[0].Priority.Should().Be(1);
        fallbacks[1].Priority.Should().Be(2);
        fallbacks[2].Priority.Should().Be(3);
    }

    [Fact]
    public void GetFallbacks_NoPrimaryMatch_ReturnsAll()
    {
        var chain = FallbackChain.Default();
        var fallbacks = chain.GetFallbacks("unknown-provider", "unknown-model");
        fallbacks.Should().HaveCount(3);
    }

    [Fact]
    public void GetFallbacks_SameProviderDifferentModel_NotExcluded()
    {
        var entries = new[]
        {
            new FallbackEntry("anthropic", "claude-sonnet-4-6", 1),
            new FallbackEntry("anthropic", "claude-haiku-4-5",  2),
        };
        var chain = new FallbackChain(entries);
        // Exclude sonnet; haiku should remain
        var fallbacks = chain.GetFallbacks("anthropic", "claude-sonnet-4-6");
        fallbacks.Should().HaveCount(1);
        fallbacks[0].Model.Should().Be("claude-haiku-4-5");
    }

    [Fact]
    public void GetFallbacks_EmptyChain_ReturnsEmpty()
    {
        var chain = new FallbackChain(Array.Empty<FallbackEntry>());
        chain.GetFallbacks("any", "any").Should().BeEmpty();
    }

    [Fact]
    public void FallbackEntry_Properties_Stored()
    {
        var entry = new FallbackEntry("openai", "gpt-4o", 1);
        entry.Provider.Should().Be("openai");
        entry.Model.Should().Be("gpt-4o");
        entry.Priority.Should().Be(1);
    }

    [Fact]
    public void Default_Chain_ContainsOpenAiFallback()
    {
        var chain = FallbackChain.Default();
        chain.GetFallbacks("none", "none").Should().Contain(e => e.Provider == "openai");
    }

    [Fact]
    public void GetFallbacks_MultipleExclusions_OnlyExcludesExactMatch()
    {
        var entries = new[]
        {
            new FallbackEntry("anthropic", "claude-haiku-4-5",  1),
            new FallbackEntry("openai",    "gpt-4o",            2),
            new FallbackEntry("openai",    "gpt-4o-mini",       3),
        };
        var chain = new FallbackChain(entries);
        var fallbacks = chain.GetFallbacks("openai", "gpt-4o");
        fallbacks.Should().HaveCount(2);
        fallbacks.Should().NotContain(e => e.Provider == "openai" && e.Model == "gpt-4o");
        fallbacks.Should().Contain(e => e.Provider == "openai" && e.Model == "gpt-4o-mini");
    }

    [Fact]
    public void GetFallbacks_AllExcluded_WhenPrimaryIsOnlyEntry()
    {
        var chain = new FallbackChain(new[] { new FallbackEntry("anthropic", "claude-sonnet-4-6", 1) });
        chain.GetFallbacks("anthropic", "claude-sonnet-4-6").Should().BeEmpty();
    }

    [Fact]
    public void Default_Chain_HaukuHasHigherPriorityNumberThanSonnet()
    {
        var chain = FallbackChain.Default();
        var allFallbacks = chain.GetFallbacks("none", "none");
        var sonnet = allFallbacks.First(e => e.Model == "claude-sonnet-4-6");
        var haiku  = allFallbacks.First(e => e.Model == "claude-haiku-4-5");
        sonnet.Priority.Should().BeLessThan(haiku.Priority);
    }
}
