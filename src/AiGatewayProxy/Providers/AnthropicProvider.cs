using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayProxy.Models;

namespace AiGatewayProxy.Providers;

public class AnthropicProvider : ILlmProvider
{
    private readonly HttpClient _http;
    private readonly string _apiKey;

    private static readonly string[] Models =
    [
        "claude-opus-4-6",
        "claude-sonnet-4-6",
        "claude-haiku-4-5"
    ];

    public AnthropicProvider(HttpClient http, string apiKey)
    {
        _http = http;
        _apiKey = apiKey;
    }

    public string ProviderName => "anthropic";
    public IReadOnlyList<string> SupportedModels => Models;
    public bool SupportsModel(string model) => Models.Contains(model);

    public async Task<ProviderResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct = default)
    {
        var payload = new
        {
            model,
            max_tokens = request.MaxTokens,
            messages = request.Messages.Select(m => new { role = m.Role, content = m.Content })
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages");
        req.Headers.Add("x-api-key", _apiKey);
        req.Headers.Add("anthropic-version", "2023-06-01");
        req.Content = JsonContent.Create(payload);

        try
        {
            var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
                return new ProviderResponse("", 0, 0, false, $"HTTP {(int)resp.StatusCode}: {body}");

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var content = root.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
            var inputTokens = root.GetProperty("usage").GetProperty("input_tokens").GetInt32();
            var outputTokens = root.GetProperty("usage").GetProperty("output_tokens").GetInt32();

            return new ProviderResponse(content, inputTokens, outputTokens, true);
        }
        catch (Exception ex)
        {
            return new ProviderResponse("", 0, 0, false, ex.Message);
        }
    }
}
