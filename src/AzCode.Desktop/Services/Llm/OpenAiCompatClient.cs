using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>
/// OpenAI 兼容的 chat/completions 客户端（DeepSeek、Moonshot、vLLM、LM Studio 等都可用）。
/// 由原 DeepSeekClient 迁移而来，请求体与行为保持不变；流式增量暂未启用，
/// onDelta 留给 providers 域实现 SSE 解析时使用。
/// </summary>
public sealed class OpenAiCompatClient : ILlmClient
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(3) };

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<ChatMessage> ChatAsync(
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cfg.EffectiveApiKey))
            throw new InvalidOperationException("未配置 DeepSeek API Key（config.json 或环境变量 AZCODE_DEEPSEEK_API_KEY）");

        // 多模态块由 ChatMessage.ToWire 翻译；纯文本消息的 content 仍是字符串，与改造前一致。
        var wireMessages = new JsonArray(messages.Select(m => (JsonNode)m.ToWire()).ToArray());

        var body = new JsonObject
        {
            ["model"] = cfg.Model,
            ["messages"] = wireMessages,
            ["temperature"] = cfg.Temperature,
        };
        if (tools.Count > 0)
        {
            body["tools"] = tools;
            body["tool_choice"] = "auto";
        }

        using var req = new HttpRequestMessage(
            HttpMethod.Post, $"{cfg.DeepSeekBaseUrl.TrimEnd('/')}/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.EffectiveApiKey);
        req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"DeepSeek {(int)resp.StatusCode}: {text}");

        var node = JsonNode.Parse(text) ?? throw new InvalidOperationException("空响应");
        var message = node["choices"]?[0]?["message"]
                      ?? throw new InvalidOperationException($"响应缺少 choices: {text}");
        return message.Deserialize<ChatMessage>(Options) ?? new ChatMessage();
    }
}
