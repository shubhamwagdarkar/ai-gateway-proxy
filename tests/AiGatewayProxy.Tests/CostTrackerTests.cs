using AiGatewayProxy.CostTracking;
using AiGatewayProxy.Models;
using FluentAssertions;

namespace AiGatewayProxy.Tests;

public class CostTrackerTests
{
    private static CostRecord MakeRecord(
        string requestId = "r1",
        string clientId = "client1",
        string provider = "anthropic",
        string model = "claude-sonnet-4-6",
        int input = 1000,
        int output = 500,
        decimal cost = 0.01m,
        DateTimeOffset? ts = null) =>
        new(requestId, clientId, provider, model, input, output, cost, ts ?? DateTimeOffset.UtcNow);

    [Fact]
    public void Record_AddsToCollection()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord());
        tracker.GetRecords().Should().HaveCount(1);
    }

    [Fact]
    public void GetRecords_Empty_ReturnsEmpty()
    {
        var tracker = new CostTracker();
        tracker.GetRecords().Should().BeEmpty();
    }

    [Fact]
    public void GetSummary_Empty_ReturnsZeros()
    {
        var tracker = new CostTracker();
        var s = tracker.GetSummary();
        s.TotalRequests.Should().Be(0);
        s.TotalCostUsd.Should().Be(0m);
        s.TotalInputTokens.Should().Be(0);
        s.TotalOutputTokens.Should().Be(0);
        s.ByModel.Should().BeEmpty();
        s.ByProvider.Should().BeEmpty();
    }

    [Fact]
    public void GetSummary_AccumulatesCorrectly()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", cost: 0.10m, input: 1000, output: 500));
        tracker.Record(MakeRecord("r2", cost: 0.05m, input: 500, output: 200));

        var s = tracker.GetSummary();
        s.TotalRequests.Should().Be(2);
        s.TotalCostUsd.Should().Be(0.15m);
        s.TotalInputTokens.Should().Be(1500);
        s.TotalOutputTokens.Should().Be(700);
    }

    [Fact]
    public void GetSummary_FiltersByClientId()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", clientId: "alice", cost: 0.10m));
        tracker.Record(MakeRecord("r2", clientId: "bob",   cost: 0.20m));

        tracker.GetSummary("alice").TotalCostUsd.Should().Be(0.10m);
        tracker.GetSummary("bob").TotalCostUsd.Should().Be(0.20m);
    }

    [Fact]
    public void GetSummary_FiltersBySince()
    {
        var tracker = new CostTracker();
        var old = DateTimeOffset.UtcNow.AddHours(-2);
        var recent = DateTimeOffset.UtcNow.AddMinutes(-10);
        var cutoff = DateTimeOffset.UtcNow.AddHours(-1);

        tracker.Record(MakeRecord("r1", cost: 0.10m, ts: old));
        tracker.Record(MakeRecord("r2", cost: 0.05m, ts: recent));

        var s = tracker.GetSummary(since: cutoff);
        s.TotalRequests.Should().Be(1);
        s.TotalCostUsd.Should().Be(0.05m);
    }

    [Fact]
    public void GetSummary_ByModel_GroupsCorrectly()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", model: "gpt-4o",    cost: 0.10m));
        tracker.Record(MakeRecord("r2", model: "gpt-4o",    cost: 0.05m));
        tracker.Record(MakeRecord("r3", model: "gpt-4o-mini", cost: 0.01m));

        var s = tracker.GetSummary();
        s.ByModel["gpt-4o"].Should().Be(0.15m);
        s.ByModel["gpt-4o-mini"].Should().Be(0.01m);
    }

    [Fact]
    public void GetSummary_ByProvider_GroupsCorrectly()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", provider: "anthropic", cost: 0.10m));
        tracker.Record(MakeRecord("r2", provider: "openai",    cost: 0.05m));
        tracker.Record(MakeRecord("r3", provider: "anthropic", cost: 0.02m));

        var s = tracker.GetSummary();
        s.ByProvider["anthropic"].Should().Be(0.12m);
        s.ByProvider["openai"].Should().Be(0.05m);
    }

    [Fact]
    public void IsOverBudget_UnderBudget_ReturnsFalse()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", clientId: "client1", cost: 0.05m));
        tracker.IsOverBudget("client1", 1.00m).Should().BeFalse();
    }

    [Fact]
    public void IsOverBudget_OverBudget_ReturnsTrue()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", clientId: "client1", cost: 2.00m));
        tracker.IsOverBudget("client1", 1.00m).Should().BeTrue();
    }

    [Fact]
    public void IsOverBudget_ExactlyAtBudget_ReturnsFalse()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", clientId: "client1", cost: 1.00m));
        tracker.IsOverBudget("client1", 1.00m).Should().BeFalse();
    }

    [Fact]
    public void IsOverBudget_OtherClientNotCounted()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", clientId: "alice", cost: 5.00m));
        tracker.IsOverBudget("bob", 1.00m).Should().BeFalse();
    }

    [Fact]
    public void GetRecords_FiltersByClientId()
    {
        var tracker = new CostTracker();
        tracker.Record(MakeRecord("r1", clientId: "alice"));
        tracker.Record(MakeRecord("r2", clientId: "bob"));

        tracker.GetRecords("alice").Should().HaveCount(1);
        tracker.GetRecords("alice")[0].ClientId.Should().Be("alice");
    }

    [Fact]
    public void GetRecords_FiltersBySince()
    {
        var tracker = new CostTracker();
        var old = DateTimeOffset.UtcNow.AddHours(-2);
        var cutoff = DateTimeOffset.UtcNow.AddHours(-1);

        tracker.Record(MakeRecord("r1", ts: old));
        tracker.Record(MakeRecord("r2", ts: DateTimeOffset.UtcNow));

        tracker.GetRecords(since: cutoff).Should().HaveCount(1);
    }

    [Fact]
    public void MultipleRecords_AllPresent()
    {
        var tracker = new CostTracker();
        for (int i = 0; i < 50; i++)
            tracker.Record(MakeRecord($"r{i}", cost: 0.001m));

        tracker.GetRecords().Should().HaveCount(50);
        tracker.GetSummary().TotalCostUsd.Should().BeApproximately(0.05m, 0.0001m);
    }

    [Fact]
    public void IsOverBudget_WithSinceFilter_OnlyCountsRecentCost()
    {
        var tracker = new CostTracker();
        var cutoff = DateTimeOffset.UtcNow.AddHours(-1);

        tracker.Record(MakeRecord("r1", clientId: "c1", cost: 5.00m, ts: DateTimeOffset.UtcNow.AddHours(-2)));
        tracker.Record(MakeRecord("r2", clientId: "c1", cost: 0.50m, ts: DateTimeOffset.UtcNow));

        tracker.IsOverBudget("c1", 1.00m, since: cutoff).Should().BeFalse();
        tracker.IsOverBudget("c1", 0.25m, since: cutoff).Should().BeTrue();
    }
}
