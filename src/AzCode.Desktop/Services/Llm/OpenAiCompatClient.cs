using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>
/// OpenAI 兼容通道：DeepSeek / 豆包（方舟）/ SiliconFlow / Moonshot / vLLM / LM Studio 等。
/// 支持 tools、SSE 流式增量与四档思考深度；网关不认思考参数时自动去参重试一次。
/// </summary>
public sealed class OpenAiCompatClient : ILlmClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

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
        var provider = cfg.ActiveProvider();
        var key = provider.ApiKey.Length > 0 ? provider.ApiKey : cfg.EffectiveApiKey;
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException($"未配置「{provider.Name}」的 API Key，请到「设置 → 模型」填写。");

        try
        {
            return await RunAsync(cfg, provider, key, messages, tools, onDelta, withThinking: true, ct);
        }
        catch (LlmException ex) when (ex.StatusCode is 400 or 422)
        {
            // ponytail: 网关参数方言太多，不去猜每个厂商的白名单，先整套去掉思考参数重试一次。
            // 若某厂商需要更精细的方言，再在 ThinkingParams 里按 host 分支。
            return await RunAsync(cfg, provider, key, messages, tools, onDelta, withThinking: false, ct);
        }
    }

    private static async Task<ChatMessage> RunAsync(
        AppConfig cfg,
        ProviderAccount provider,
        string key,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        bool withThinking,
        CancellationToken ct)
    {
        var stream = onDelta is not null;
        var body = new JsonObject
        {
            ["model"] = ModelOf(cfg, provider),
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)m.ToWire()).ToArray()),
            ["temperature"] = cfg.Temperature,
        };
        if (stream) body["stream"] = true;
        if (tools.Count > 0)
        {
            body["tools"] = tools.DeepClone();
            body["tool_choice"] = "auto";
        }
        if (withThinking) ThinkingParams.Apply(body, provider, cfg.Thinking);

        var url = $"{BaseOf(provider).TrimEnd('/')}/chat/completions";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var resp = await Http.SendAsync(
            req, stream ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead, ct);

        if (!resp.IsSuccessStatusCode)
        {
            var error = await resp.Content.ReadAsStringAsync(ct);
            throw new LlmException((int)resp.StatusCode, LlmErrors.Describe((int)resp.StatusCode, error));
        }

        return stream
            ? await ReadStreamAsync(resp, onDelta!, ct)
            : await ReadOnceAsync(resp, ct);
    }

    private static async Task<ChatMessage> ReadOnceAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        var text = await resp.Content.ReadAsStringAsync(ct);
        var node = JsonNode.Parse(text) ?? throw new InvalidOperationException("模型返回了空响应");
        var message = node["choices"]?[0]?["message"]
                      ?? throw new InvalidOperationException($"响应缺少 choices：{LlmErrors.Snip(text)}");

        var result = message.Deserialize<ChatMessage>(Options) ?? new ChatMessage();
        result.ContentParts = null;
        return result;
    }

    private static async Task<ChatMessage> ReadStreamAsync(
        HttpResponseMessage resp, Action<string> onDelta, CancellationToken ct)
    {
        var content = new StringBuilder();
        var calls = new Dictionary<int, StreamToolCall>();

        await foreach (var line in SseReader.LinesAsync(resp, ct))
        {
            var payload = SseReader.Payload(line);
            if (payload.Length == 0) continue;
            if (payload == "[DONE]") break;

            JsonNode? chunk;
            try { chunk = JsonNode.Parse(payload); }
            catch (JsonException) { continue; }

            var delta = chunk?["choices"]?[0]?["delta"];
            if (delta is null) continue;

            if (delta["content"]?.ToString() is { Length: > 0 } text)
            {
                content.Append(text);
                onDelta(text);
            }

            if (delta["tool_calls"] is not JsonArray toolCalls) continue;
            foreach (var node in toolCalls)
            {
                if (node is not JsonObject tc) continue;
                var index = tc["index"]?.GetValue<int>() ?? 0;
                if (!calls.TryGetValue(index, out var entry))
                {
                    entry = new StreamToolCall();
                    calls[index] = entry;
                }
                if (tc["id"]?.ToString() is { Length: > 0 } id) entry.Id = id;
                if (tc["function"] is JsonObject fn)
                {
                    if (fn["name"]?.ToString() is { Length: > 0 } name) entry.Name = name;
                    if (fn["arguments"]?.ToString() is { } fragment) entry.Arguments.Append(fragment);
                }
            }
        }

        var message = new ChatMessage { Role = "assistant", Content = content.Length > 0 ? content.ToString() : null };
        if (calls.Count > 0)
        {
            message.ToolCalls = calls.OrderBy(kv => kv.Key).Select(kv => new ToolCall
            {
                Id = kv.Value.Id.Length > 0 ? kv.Value.Id : $"call_{kv.Key}",
                Type = "function",
                Function = new FunctionCall
                {
                    Name = kv.Value.Name,
                    Arguments = kv.Value.Arguments.Length > 0 ? kv.Value.Arguments.ToString() : "{}",
                },
            }).ToList();
        }
        return message;
    }

    public static string BaseOf(ProviderAccount provider) =>
        string.IsNullOrWhiteSpace(provider.BaseUrl) ? "https://api.deepseek.com/v1" : provider.BaseUrl.Trim();

    private static string ModelOf(AppConfig cfg, ProviderAccount provider) =>
        !string.IsNullOrWhiteSpace(cfg.Model) ? cfg.Model
        : !string.IsNullOrWhiteSpace(provider.Model) ? provider.Model
        : "deepseek-chat";

    private sealed class StreamToolCall
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public StringBuilder Arguments { get; } = new();
    }
}

/// <summary>四档思考深度 → 各厂商请求参数。</summary>
public static class ThinkingParams
{
    public static void Apply(JsonObject body, ProviderAccount provider, ThinkingLevel level)
    {
        switch (provider.Kind)
        {
            case ProviderKind.Anthropic:
                // Anthropic 用 thinking.budget_tokens，且开启后不能传 temperature。
                if (level is ThinkingLevel.Standard or ThinkingLevel.Deep)
                {
                    body["thinking"] = new JsonObject
                    {
                        ["type"] = "enabled",
                        ["budget_tokens"] = level == ThinkingLevel.Deep ? 6000 : 2048,
                    };
                    body.Remove("temperature");
                }
                break;

            case ProviderKind.Gemini:
                body["generationConfig"] = new JsonObject
                {
                    ["temperature"] = body["temperature"]?.GetValue<double>() ?? 0.2,
                    ["thinkingConfig"] = new JsonObject { ["thinkingBudget"] = GeminiBudget(level) },
                };
                body.Remove("temperature");
                break;

            default:
                // OpenAI 兼容的方言：DeepSeek 等认 reasoning_effort，方舟/豆包认 thinking.type。
                if (level == ThinkingLevel.Off)
                {
                    body["thinking"] = new JsonObject { ["type"] = "disabled" };
                    return;
                }
                body["reasoning_effort"] = level switch
                {
                    ThinkingLevel.Fast => "low",
                    ThinkingLevel.Standard => "medium",
                    _ => "high",
                };
                if (LooksLikeArk(provider))
                    body["thinking"] = new JsonObject { ["type"] = "enabled" };
                break;
        }
    }

    private static bool LooksLikeArk(ProviderAccount provider) =>
        provider.BaseUrl.Contains("volces.com", StringComparison.OrdinalIgnoreCase) ||
        provider.Name.Contains("豆包", StringComparison.Ordinal) ||
        provider.Name.Contains("方舟", StringComparison.Ordinal);

    /// <summary>Gemini thinkingConfig.thinkingBudget：0 关闭，正数为预算 token。</summary>
    public static int GeminiBudget(ThinkingLevel level) => level switch
    {
        ThinkingLevel.Off => 0,
        ThinkingLevel.Fast => 512,
        ThinkingLevel.Standard => 2048,
        _ => 8192,
    };
}
