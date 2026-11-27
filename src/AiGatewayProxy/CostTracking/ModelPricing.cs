namespace AiGatewayProxy.CostTracking;

public static class ModelPricing
{
    // USD per 1M tokens (input, output)
    private static readonly Dictionary<string, (decimal InputPer1M, decimal OutputPer1M)> Prices = new()
    {
        ["claude-opus-4-6"]   = (15.00m,  75.00m),
        ["claude-sonnet-4-6"] = ( 3.00m,  15.00m),
        ["claude-haiku-4-5"]  = ( 0.80m,   4.00m),
        ["gpt-4o"]            = ( 5.00m,  15.00m),
        ["gpt-4o-mini"]       = ( 0.15m,   0.60m),
        ["gpt-4-turbo"]       = (10.00m,  30.00m),
    };

    public static decimal ComputeCost(string model, int inputTokens, int outputTokens)
    {
        if (!Prices.TryGetValue(model, out var price))
            return 0m;

        return (inputTokens / 1_000_000m * price.InputPer1M)
             + (outputTokens / 1_000_000m * price.OutputPer1M);
    }

    public static bool HasPricing(string model) => Prices.ContainsKey(model);

    public static IReadOnlyDictionary<string, (decimal InputPer1M, decimal OutputPer1M)> AllPrices => Prices;
}
