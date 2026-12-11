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

    public Task<ChatMessage> ChatAsync(
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct) =>
        LlmFallback.StreamOrOnceAsync(onDelta, send => SendAsync(cfg, messages, tools, send, ct), ct);

    private static async Task<ChatMessage> SendAsync(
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

        var sendsThinking = ThinkingParams.WouldApply(provider, cfg.Thinking);
        try
        {
            return await RunAsync(cfg, provider, key, messages, tools, onDelta, sendsThinking, ct);
        }
        catch (LlmException ex) when (
            sendsThinking && ex.StatusCode is 400 or 422 && ThinkingParams.RejectsThinking(provider, ex.Message))
        {
            // 网关不认这家方言：去掉思考参数重试一次，别让整个任务中断。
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

/// <summary>思考参数的方言，翻译规则照搬 Android 端 adapters/*Adapter.kt。</summary>
public enum ThinkingDialect
{
    OpenAi,
    DeepSeek,
    Doubao,
    Anthropic,
    Gemini,
}

/// <summary>四档思考深度 → 各厂商请求参数。</summary>
public static class ThinkingParams
{
    /// <summary>按协议族 + Base URL/名称识别厂商方言（DeepSeek 的 think_effort、方舟的 reasoning…）。</summary>
    public static ThinkingDialect DialectOf(ProviderAccount provider)
    {
        if (provider.Kind == ProviderKind.Anthropic) return ThinkingDialect.Anthropic;
        if (provider.Kind == ProviderKind.Gemini) return ThinkingDialect.Gemini;

        var url = provider.BaseUrl ?? "";
        var name = provider.Name ?? "";
        if (url.Contains("deepseek", StringComparison.OrdinalIgnoreCase)
            || name.Contains("deepseek", StringComparison.OrdinalIgnoreCase))
            return ThinkingDialect.DeepSeek;

        if (url.Contains("volces.com", StringComparison.OrdinalIgnoreCase)
            || url.Contains("ark.cn", StringComparison.OrdinalIgnoreCase)
            || name.Contains("豆包", StringComparison.Ordinal)
            || name.Contains("方舟", StringComparison.Ordinal))
            return ThinkingDialect.Doubao;

        return ThinkingDialect.OpenAi;
    }

    /// <summary>该账号在这个档位下是否真的会多带思考字段（决定要不要做去参重试）。</summary>
    public static bool WouldApply(ProviderAccount provider, ThinkingLevel level) => DialectOf(provider) switch
    {
        // DeepSeek / 方舟即使关闭思考也要显式下发开关字段。
        ThinkingDialect.DeepSeek or ThinkingDialect.Doubao => true,
        ThinkingDialect.Anthropic => level is ThinkingLevel.Standard or ThinkingLevel.Deep,
        ThinkingDialect.Gemini => true,
        // 官方 OpenAI 兼容体：关闭时完全不带 reasoning_effort。
        _ => level != ThinkingLevel.Off,
    };

    /// <summary>OpenAI 兼容体的思考字段（Anthropic / Gemini 在各自适配器里构造请求体）。</summary>
    public static void Apply(JsonObject body, ProviderAccount provider, ThinkingLevel level)
    {
        switch (DialectOf(provider))
        {
            case ThinkingDialect.DeepSeek:
                body["think_effort"] = new JsonObject { ["enable"] = level != ThinkingLevel.Off };
                if (level != ThinkingLevel.Off) body["reasoning_effort"] = Effort(level);
                break;

            case ThinkingDialect.Doubao:
                body["reasoning"] = level == ThinkingLevel.Off ? "disabled" : "enabled";
                break;

            case ThinkingDialect.OpenAi:
                if (level != ThinkingLevel.Off) body["reasoning_effort"] = Effort(level);
                break;
        }
    }

    private static string Effort(ThinkingLevel level) => level switch
    {
        ThinkingLevel.Fast => "low",
        ThinkingLevel.Standard => "medium",
        _ => "high",
    };

    /// <summary>该方言用到哪些思考字段：只有网关报错真的点到这些字段才值得去参重试。</summary>
    public static IReadOnlyList<string> KeysOf(ProviderAccount provider) => DialectOf(provider) switch
    {
        ThinkingDialect.DeepSeek => new[] { "think_effort", "reasoning_effort" },
        ThinkingDialect.Doubao => new[] { "reasoning" },
        ThinkingDialect.Anthropic => new[] { "thinking", "budget_tokens" },
        ThinkingDialect.Gemini => new[] { "thinkingConfig", "thinkingBudget" },
        _ => new[] { "reasoning_effort" },
    };

    /// <summary>网关的 400/422 是否在抱怨思考参数（照搬 Android LLMService 的判断）。</summary>
    public static bool RejectsThinking(ProviderAccount provider, string message) =>
        KeysOf(provider).Any(key => message.Contains(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Gemini thinkingConfig.thinkingBudget：0 关闭，正数为预算 token。</summary>
    public static int GeminiBudget(ThinkingLevel level) => level switch
    {
        ThinkingLevel.Off => 0,
        ThinkingLevel.Fast => 512,
        ThinkingLevel.Standard => 2048,
        _ => 8192,
    };
}
