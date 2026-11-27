namespace AiGatewayProxy.Routing;

public record FallbackEntry(string Provider, string Model, int Priority);

public interface IFallbackChain
{
    IReadOnlyList<FallbackEntry> GetFallbacks(string primaryProvider, string primaryModel);
}

public class FallbackChain : IFallbackChain
{
    private readonly List<FallbackEntry> _entries;

    public FallbackChain(IEnumerable<FallbackEntry> entries)
    {
        _entries = entries.OrderBy(e => e.Priority).ToList();
    }

    // Default chain: sonnet → haiku → gpt-4o-mini
    public static FallbackChain Default() => new(
    [
        new FallbackEntry("anthropic", "claude-sonnet-4-6", 1),
        new FallbackEntry("anthropic", "claude-haiku-4-5",  2),
        new FallbackEntry("openai",    "gpt-4o-mini",       3),
    ]);

    public IReadOnlyList<FallbackEntry> GetFallbacks(string primaryProvider, string primaryModel)
    {
        return _entries
            .Where(e => !(e.Provider == primaryProvider && e.Model == primaryModel))
            .ToList();
    }
}
