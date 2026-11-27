using System.Collections.Concurrent;
using AiGatewayProxy.Models;

namespace AiGatewayProxy.CostTracking;

public class CostTracker : ICostTracker
{
    private readonly ConcurrentBag<CostRecord> _records = new();

    public void Record(CostRecord record) => _records.Add(record);

    public CostSummary GetSummary(string? clientId = null, DateTimeOffset? since = null)
    {
        var records = Filter(clientId, since);

        return new CostSummary(
            TotalRequests: records.Count,
            TotalCostUsd: records.Sum(r => r.CostUsd),
            TotalInputTokens: records.Sum(r => (long)r.InputTokens),
            TotalOutputTokens: records.Sum(r => (long)r.OutputTokens),
            ByModel: records
                .GroupBy(r => r.Model)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.CostUsd)),
            ByProvider: records
                .GroupBy(r => r.Provider)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.CostUsd))
        );
    }

    public IReadOnlyList<CostRecord> GetRecords(string? clientId = null, DateTimeOffset? since = null)
        => Filter(clientId, since);

    public bool IsOverBudget(string clientId, decimal budgetUsd, DateTimeOffset? since = null)
    {
        var summary = GetSummary(clientId, since);
        return summary.TotalCostUsd > budgetUsd;
    }

    private List<CostRecord> Filter(string? clientId, DateTimeOffset? since)
    {
        IEnumerable<CostRecord> q = _records;
        if (clientId is not null) q = q.Where(r => r.ClientId == clientId);
        if (since is not null)    q = q.Where(r => r.Timestamp >= since);
        return q.ToList();
    }
}
