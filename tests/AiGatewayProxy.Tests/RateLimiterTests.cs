using AiGatewayProxy.RateLimiting;
using FluentAssertions;

namespace AiGatewayProxy.Tests;

public class RateLimiterTests
{
    private static SlidingWindowRateLimiter BuildLimiter(int max, TimeSpan window, Func<DateTime>? clock = null)
        => new(new RateLimitConfig(max, window), clock);

    [Fact]
    public void IsAllowed_FirstRequest_ReturnsTrue()
    {
        var limiter = BuildLimiter(5, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("client1", "gpt-4o").Should().BeTrue();
    }

    [Fact]
    public void IsAllowed_UpToMaxRequests_AllAllowed()
    {
        var limiter = BuildLimiter(3, TimeSpan.FromMinutes(1));
        for (int i = 0; i < 3; i++)
            limiter.IsAllowed("client1", "gpt-4o").Should().BeTrue();
    }

    [Fact]
    public void IsAllowed_ExceedsMax_ReturnsFalse()
    {
        var limiter = BuildLimiter(3, TimeSpan.FromMinutes(1));
        for (int i = 0; i < 3; i++)
            limiter.IsAllowed("client1", "gpt-4o");

        limiter.IsAllowed("client1", "gpt-4o").Should().BeFalse();
    }

    [Fact]
    public void IsAllowed_AfterWindowExpires_AllowsAgain()
    {
        var now = DateTime.UtcNow;
        var clock = new MockClock(now);
        var limiter = BuildLimiter(2, TimeSpan.FromSeconds(10), () => clock.Now);

        limiter.IsAllowed("client1", "model").Should().BeTrue();
        limiter.IsAllowed("client1", "model").Should().BeTrue();
        limiter.IsAllowed("client1", "model").Should().BeFalse();

        // Advance past window
        clock.Advance(TimeSpan.FromSeconds(11));
        limiter.IsAllowed("client1", "model").Should().BeTrue();
    }

    [Fact]
    public void IsAllowed_DifferentClients_IndependentWindows()
    {
        var limiter = BuildLimiter(2, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("clientA", "model").Should().BeTrue();
        limiter.IsAllowed("clientA", "model").Should().BeTrue();
        limiter.IsAllowed("clientA", "model").Should().BeFalse();

        // clientB is unaffected
        limiter.IsAllowed("clientB", "model").Should().BeTrue();
    }

    [Fact]
    public void IsAllowed_DifferentModels_IndependentWindows()
    {
        var limiter = BuildLimiter(1, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("client1", "gpt-4o").Should().BeTrue();
        limiter.IsAllowed("client1", "gpt-4o").Should().BeFalse();

        // Different model is unaffected
        limiter.IsAllowed("client1", "claude-sonnet-4-6").Should().BeTrue();
    }

    [Fact]
    public void GetRemainingQuota_Fresh_ReturnsMax()
    {
        var limiter = BuildLimiter(10, TimeSpan.FromMinutes(1));
        limiter.GetRemainingQuota("client1", "model").Should().Be(10);
    }

    [Fact]
    public void GetRemainingQuota_AfterRequests_DecrementsCorrectly()
    {
        var limiter = BuildLimiter(10, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("client1", "model");
        limiter.IsAllowed("client1", "model");
        limiter.GetRemainingQuota("client1", "model").Should().Be(8);
    }

    [Fact]
    public void GetRemainingQuota_AtZero_ReturnsZero()
    {
        var limiter = BuildLimiter(2, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("client1", "model");
        limiter.IsAllowed("client1", "model");
        limiter.IsAllowed("client1", "model"); // blocked but quota stays at 0
        limiter.GetRemainingQuota("client1", "model").Should().Be(0);
    }

    [Fact]
    public void Reset_WithModel_ClearsSpecificKey()
    {
        var limiter = BuildLimiter(1, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("client1", "model");
        limiter.IsAllowed("client1", "model").Should().BeFalse();

        limiter.Reset("client1", "model");
        limiter.IsAllowed("client1", "model").Should().BeTrue();
    }

    [Fact]
    public void Reset_WithoutModel_ClearsAllClientKeys()
    {
        var limiter = BuildLimiter(1, TimeSpan.FromMinutes(1));
        limiter.IsAllowed("client1", "modelA");
        limiter.IsAllowed("client1", "modelB");

        limiter.Reset("client1");
        limiter.GetRemainingQuota("client1", "modelA").Should().Be(1);
        limiter.GetRemainingQuota("client1", "modelB").Should().Be(1);
    }

    [Fact]
    public void RateLimitConfig_DefaultValues()
    {
        var config = RateLimitConfig.Default;
        config.MaxRequests.Should().Be(60);
        config.WindowDuration.Should().Be(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void IsAllowed_SlidingWindow_OldEntriesPruned()
    {
        var now = DateTime.UtcNow;
        var clock = new MockClock(now);
        var limiter = BuildLimiter(2, TimeSpan.FromSeconds(10), () => clock.Now);

        // Fill window at t=0
        limiter.IsAllowed("c", "m").Should().BeTrue();
        limiter.IsAllowed("c", "m").Should().BeTrue();
        limiter.IsAllowed("c", "m").Should().BeFalse();

        // Advance 5s — only the first entry expires if window is exactly 10s
        // Advance 11s — both entries from t=0 expire
        clock.Advance(TimeSpan.FromSeconds(11));
        // Now we can make 2 more
        limiter.IsAllowed("c", "m").Should().BeTrue();
        limiter.IsAllowed("c", "m").Should().BeTrue();
        limiter.IsAllowed("c", "m").Should().BeFalse();
    }
}

internal class MockClock(DateTime initial)
{
    public DateTime Now { get; private set; } = initial;
    public void Advance(TimeSpan delta) => Now = Now.Add(delta);
}
