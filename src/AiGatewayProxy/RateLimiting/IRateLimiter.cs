namespace AiGatewayProxy.RateLimiting;

public interface IRateLimiter
{
    bool IsAllowed(string clientId, string model);
    int GetRemainingQuota(string clientId, string model);
    void Reset(string clientId, string? model = null);
}

public record RateLimitConfig(int MaxRequests, TimeSpan WindowDuration)
{
    public static RateLimitConfig Default => new(60, TimeSpan.FromMinutes(1));
}
