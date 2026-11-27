using AiGatewayProxy.Models;

namespace AiGatewayProxy.CostTracking;

public interface ICostTracker
{
    void Record(CostRecord record);
    CostSummary GetSummary(string? clientId = null, DateTimeOffset? since = null);
    IReadOnlyList<CostRecord> GetRecords(string? clientId = null, DateTimeOffset? since = null);
    bool IsOverBudget(string clientId, decimal budgetUsd, DateTimeOffset? since = null);
}
