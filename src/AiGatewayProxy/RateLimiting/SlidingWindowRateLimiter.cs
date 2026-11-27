using System.Collections.Concurrent;

namespace AiGatewayProxy.RateLimiting;

public class SlidingWindowRateLimiter : IRateLimiter
{
    private readonly RateLimitConfig _config;
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _windows = new();
    private readonly Func<DateTime> _clock;

    public SlidingWindowRateLimiter(RateLimitConfig? config = null, Func<DateTime>? clock = null)
    {
        _config = config ?? RateLimitConfig.Default;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    public bool IsAllowed(string clientId, string model)
    {
        var key = BuildKey(clientId, model);
        var now = _clock();
        var window = _windows.GetOrAdd(key, _ => new Queue<DateTime>());

        lock (window)
        {
            Prune(window, now);

            if (window.Count >= _config.MaxRequests)
                return false;

            window.Enqueue(now);
            return true;
        }
    }

    public int GetRemainingQuota(string clientId, string model)
    {
        var key = BuildKey(clientId, model);
        var now = _clock();

        if (!_windows.TryGetValue(key, out var window))
            return _config.MaxRequests;

        lock (window)
        {
            Prune(window, now);
            return Math.Max(0, _config.MaxRequests - window.Count);
        }
    }

    public void Reset(string clientId, string? model = null)
    {
        if (model is not null)
        {
            _windows.TryRemove(BuildKey(clientId, model), out _);
            return;
        }

        // Remove all keys for this client
        var keysToRemove = _windows.Keys
            .Where(k => k.StartsWith($"{clientId}:", StringComparison.Ordinal))
            .ToList();

        foreach (var key in keysToRemove)
            _windows.TryRemove(key, out _);
    }

    private void Prune(Queue<DateTime> window, DateTime now)
    {
        var cutoff = now - _config.WindowDuration;
        while (window.Count > 0 && window.Peek() <= cutoff)
            window.Dequeue();
    }

    private static string BuildKey(string clientId, string model) => $"{clientId}:{model}";
}
