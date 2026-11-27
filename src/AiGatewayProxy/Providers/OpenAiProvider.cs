using System.Net.Http.Json;
using System.Text.Json;
using AiGatewayProxy.Models;

namespace AiGatewayProxy.Providers;

public class OpenAiProvider : ILlmProvider
{
    private readonly HttpClient _http;
    private readonly string _apiKey;

    private static readonly string[] Models =
    [
        "gpt-4o",
        "gpt-4o-mini",
        "gpt-4-turbo"
    ];

    public OpenAiProvider(HttpClient http, string apiKey)
    {
        _http = http;
        _apiKey = apiKey;
    }

    public string ProviderName => "openai";
    public IReadOnlyList<string> SupportedModels => Models;
    public bool SupportsModel(string model) => Models.Contains(model);

    public async Task<ProviderResponse> CompleteAsync(LlmRequest request, string model, CancellationToken ct = default)
    {
        var payload = new
        {
            model,
            max_tokens = request.MaxTokens,
            temperature = request.Temperature,
            messages = request.Messages.Select(m => new { role = m.Role, content = m.Content })
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions");
        req.Headers.Add("Authorization", $"Bearer {_apiKey}");
        req.Content = JsonContent.Create(payload);

        try
        {
            var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
                return new ProviderResponse("", 0, 0, false, $"HTTP {(int)resp.StatusCode}: {body}");

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var content = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
            var usage = root.GetProperty("usage");
            var inputTokens = usage.GetProperty("prompt_tokens").GetInt32();
            var outputTokens = usage.GetProperty("completion_tokens").GetInt32();

            return new ProviderResponse(content, inputTokens, outputTokens, true);
        }
        catch (Exception ex)
        {
            return new ProviderResponse("", 0, 0, false, ex.Message);
        }
    }
}
