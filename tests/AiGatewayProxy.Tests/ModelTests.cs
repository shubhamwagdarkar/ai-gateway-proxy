using AiGatewayProxy.CostTracking;
using AiGatewayProxy.Models;
using AiGatewayProxy.Providers;
using FluentAssertions;

namespace AiGatewayProxy.Tests;

public class ModelTests
{
    // --- LlmRequest ---

    [Fact]
    public void LlmRequest_DefaultValues_AreCorrect()
    {
        var req = new LlmRequest("r1", "client1", [new Message("user", "hello")]);
        req.PreferredModel.Should().Be("claude-sonnet-4-6");
        req.PreferredProvider.Should().Be("anthropic");
        req.MaxTokens.Should().Be(1024);
        req.Temperature.Should().Be(0.7);
        req.FallbackEnabled.Should().BeTrue();
        req.CostLimitUsd.Should().BeNull();
    }

    [Fact]
    public void LlmRequest_CustomValues_AreStored()
    {
        var msgs = new List<Message> { new("user", "hi") };
        var req = new LlmRequest("r2", "client2", msgs, "gpt-4o", "openai", 512, 0.5, false, 0.10m);
        req.PreferredModel.Should().Be("gpt-4o");
        req.PreferredProvider.Should().Be("openai");
        req.MaxTokens.Should().Be(512);
        req.FallbackEnabled.Should().BeFalse();
        req.CostLimitUsd.Should().Be(0.10m);
    }

    // --- Message ---

    [Fact]
    public void Message_Properties_AreStored()
    {
        var m = new Message("user", "hello");
        m.Role.Should().Be("user");
        m.Content.Should().Be("hello");
    }

    [Fact]
    public void Message_System_RoleStored()
    {
        var m = new Message("system", "You are helpful.");
        m.Role.Should().Be("system");
    }

    // --- LlmResponse ---

    [Fact]
    public void LlmResponse_AllProperties_Stored()
    {
        var r = new LlmResponse("r1", "content", "gpt-4o", "openai", 100, 50, 300, 0.001m, false, 1);
        r.RequestId.Should().Be("r1");
        r.Content.Should().Be("content");
        r.Model.Should().Be("gpt-4o");
        r.Provider.Should().Be("openai");
        r.InputTokens.Should().Be(100);
        r.OutputTokens.Should().Be(50);
        r.LatencyMs.Should().Be(300);
        r.CostUsd.Should().Be(0.001m);
        r.WasFallback.Should().BeFalse();
        r.AttemptCount.Should().Be(1);
    }

    [Fact]
    public void LlmResponse_WasFallback_True()
    {
        var r = new LlmResponse("r2", "text", "gpt-4o-mini", "openai", 50, 20, 200, 0.0001m, true, 2);
        r.WasFallback.Should().BeTrue();
        r.AttemptCount.Should().Be(2);
    }

    // --- CostRecord ---

    [Fact]
    public void CostRecord_AllProperties_Stored()
    {
        var ts = DateTimeOffset.UtcNow;
        var cr = new CostRecord("r1", "client1", "anthropic", "claude-sonnet-4-6", 500, 200, 0.005m, ts);
        cr.RequestId.Should().Be("r1");
        cr.ClientId.Should().Be("client1");
        cr.Provider.Should().Be("anthropic");
        cr.Model.Should().Be("claude-sonnet-4-6");
        cr.InputTokens.Should().Be(500);
        cr.OutputTokens.Should().Be(200);
        cr.CostUsd.Should().Be(0.005m);
        cr.Timestamp.Should().Be(ts);
    }

    // --- CostSummary ---

    [Fact]
    public void CostSummary_Properties_Accessible()
    {
        var s = new CostSummary(5, 1.50m, 10000, 4000,
            new Dictionary<string, decimal> { ["gpt-4o"] = 1.0m },
            new Dictionary<string, decimal> { ["openai"] = 1.5m });

        s.TotalRequests.Should().Be(5);
        s.TotalCostUsd.Should().Be(1.50m);
        s.TotalInputTokens.Should().Be(10000);
        s.TotalOutputTokens.Should().Be(4000);
        s.ByModel["gpt-4o"].Should().Be(1.0m);
        s.ByProvider["openai"].Should().Be(1.5m);
    }

    // --- RouteResult ---

    [Fact]
    public void RouteResult_Success()
    {
        var rr = new RouteResult("anthropic", "claude-sonnet-4-6", true);
        rr.Provider.Should().Be("anthropic");
        rr.Model.Should().Be("claude-sonnet-4-6");
        rr.Success.Should().BeTrue();
        rr.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public void RouteResult_Failure_HasErrorMessage()
    {
        var rr = new RouteResult("openai", "gpt-4o", false, "timeout");
        rr.Success.Should().BeFalse();
        rr.ErrorMessage.Should().Be("timeout");
    }

    // --- ProviderResponse ---

    [Fact]
    public void ProviderResponse_Success_NoError()
    {
        var pr = new ProviderResponse("hello", 10, 5, true);
        pr.Content.Should().Be("hello");
        pr.InputTokens.Should().Be(10);
        pr.OutputTokens.Should().Be(5);
        pr.Success.Should().BeTrue();
        pr.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public void ProviderResponse_Failure_HasError()
    {
        var pr = new ProviderResponse("", 0, 0, false, "HTTP 429");
        pr.Success.Should().BeFalse();
        pr.ErrorMessage.Should().Be("HTTP 429");
    }

    // --- ModelPricing ---

    [Theory]
    [InlineData("claude-sonnet-4-6", 1_000_000, 0, 3.00)]
    [InlineData("claude-sonnet-4-6", 0, 1_000_000, 15.00)]
    [InlineData("gpt-4o-mini",       1_000_000, 0, 0.15)]
    [InlineData("gpt-4o",            1_000_000, 0, 5.00)]
    public void ModelPricing_ComputeCost_KnownModels(string model, int input, int output, double expectedUsd)
    {
        var cost = ModelPricing.ComputeCost(model, input, output);
        cost.Should().BeApproximately((decimal)expectedUsd, 0.001m);
    }

    [Fact]
    public void ModelPricing_UnknownModel_ReturnsZero()
    {
        ModelPricing.ComputeCost("unknown-model-xyz", 1_000_000, 1_000_000).Should().Be(0m);
    }

    [Fact]
    public void ModelPricing_HasPricing_KnownModel()
    {
        ModelPricing.HasPricing("claude-haiku-4-5").Should().BeTrue();
        ModelPricing.HasPricing("unknown-xyz").Should().BeFalse();
    }

    [Fact]
    public void ModelPricing_AllPrices_ContainsSixModels()
    {
        ModelPricing.AllPrices.Should().HaveCount(6);
    }
}
