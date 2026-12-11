using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>
/// Anthropic messages 协议适配器：system 独立字段、tool_use/tool_result 内容块、SSE 增量。
/// 附件：图片转 base64 image 块，音频/文件降级成文本说明（Anthropic 不接受音频）。
/// </summary>
public sealed class AnthropicClient : ILlmClient
{
    private const string ApiVersion = "2023-06-01";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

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
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
            throw new InvalidOperationException($"未配置「{provider.Name}」的 API Key，请到「设置 → 模型」填写。");

        var sendsThinking = ThinkingParams.WouldApply(provider, cfg.Thinking);
        try
        {
            return await RunAsync(cfg, provider, messages, tools, onDelta, sendsThinking, ct);
        }
        catch (LlmException ex) when (
            sendsThinking && ex.StatusCode is 400 or 422 && ThinkingParams.RejectsThinking(provider, ex.Message))
        {
            // 老模型/中转网关不认 thinking：去掉预算再试一次。
            return await RunAsync(cfg, provider, messages, tools, onDelta, withThinking: false, ct);
        }
    }

    private static async Task<ChatMessage> RunAsync(
        AppConfig cfg,
        ProviderAccount provider,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        bool withThinking,
        CancellationToken ct)
    {
        var stream = onDelta is not null;
        var body = BuildBody(cfg, provider, messages, tools, stream, withThinking);

        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint(provider));
        req.Headers.Add("x-api-key", provider.ApiKey);
        req.Headers.Add("anthropic-version", ApiVersion);
        req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var resp = await Http.SendAsync(
            req, stream ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead, ct);

        if (!resp.IsSuccessStatusCode)
        {
            var error = await resp.Content.ReadAsStringAsync(ct);
            throw new LlmException((int)resp.StatusCode, LlmErrors.Describe((int)resp.StatusCode, error));
        }

        return stream ? await ReadStreamAsync(resp, onDelta!, ct) : await ReadOnceAsync(resp, ct);
    }

    private static string Endpoint(ProviderAccount provider)
    {
        var baseUrl = string.IsNullOrWhiteSpace(provider.BaseUrl)
            ? "https://api.anthropic.com"
            : provider.BaseUrl.TrimEnd('/');
        return baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? $"{baseUrl}/messages"
            : $"{baseUrl}/v1/messages";
    }

    private static JsonObject BuildBody(
        AppConfig cfg,
        ProviderAccount provider,
        List<ChatMessage> messages,
        JsonArray tools,
        bool stream,
        bool withThinking)
    {
        // tool_result 里只有 id，需要先从历史上的 tool_calls 反查函数名（Gemini 需要，Anthropic 不需要但统一保留）。
        var system = new StringBuilder();
        var wire = new JsonArray();

        JsonArray? pendingToolResults = null;

        foreach (var message in messages)
        {
            switch (message.Role)
            {
                case "system":
                    if (!string.IsNullOrWhiteSpace(message.Content)) system.AppendLine(message.Content);
                    continue;

                case "assistant":
                {
                    pendingToolResults = null;
                    var blocks = new JsonArray();
                    if (!string.IsNullOrWhiteSpace(message.Content))
                        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = message.Content });
                    foreach (var call in message.ToolCalls ?? new List<ToolCall>())
                    {
                        blocks.Add(new JsonObject
                        {
                            ["type"] = "tool_use",
                            ["id"] = call.Id,
                            ["name"] = call.Function.Name,
                            ["input"] = ParseObject(call.Function.Arguments),
                        });
                    }
                    if (blocks.Count > 0) wire.Add(new JsonObject { ["role"] = "assistant", ["content"] = blocks });
                    continue;
                }

                case "tool":
                {
                    // Anthropic 要求 tool_result 放在 user 消息的内容块里。
                    if (pendingToolResults is null
                        || wire.Count == 0
                        || wire[wire.Count - 1] is not JsonObject last
                        || last["role"]?.ToString() != "user")
                    {
                        pendingToolResults = new JsonArray();
                        wire.Add(new JsonObject { ["role"] = "user", ["content"] = pendingToolResults });
                    }
                    pendingToolResults.Add(new JsonObject
                    {
                        ["type"] = "tool_result",
                        ["tool_use_id"] = message.ToolCallId ?? "",
                        ["content"] = message.Content ?? "",
                    });
                    continue;
                }

                default:
                {
                    pendingToolResults = null;
                    wire.Add(new JsonObject { ["role"] = "user", ["content"] = UserBlocks(message) });
                    continue;
                }
            }
        }

        var body = new JsonObject
        {
            ["model"] = string.IsNullOrWhiteSpace(cfg.Model) ? provider.Model : cfg.Model,
            ["max_tokens"] = 8192,
            ["messages"] = wire,
        };
        if (system.Length > 0) body["system"] = system.ToString().TrimEnd();
        if (stream) body["stream"] = true;
        if (tools.Count > 0) body["tools"] = TranslateTools(tools);
        if (withThinking && cfg.Thinking is ThinkingLevel.Standard or ThinkingLevel.Deep)
            body["thinking"] = new JsonObject
            {
                ["type"] = "enabled",
                // 预算必须小于 max_tokens（8192）；深度档 6000 留出发言余量。
                ["budget_tokens"] = cfg.Thinking == ThinkingLevel.Deep ? 6000 : 2048,
            };
        else
            body["temperature"] = cfg.Temperature;

        return body;
    }

    /// <summary>用户消息 → 内容块（文本 / 图片），不支持的类型降级为文本说明。</summary>
    private static JsonArray UserBlocks(ChatMessage message)
    {
        var blocks = new JsonArray();

        // 正文先落一个 text 块：即使同时带图片，也不能丢提示词。
        if (!string.IsNullOrWhiteSpace(message.Content))
            blocks.Add(new JsonObject { ["type"] = "text", ["text"] = message.Content });

        var parts = message.ContentParts;
        if (parts is not { Count: > 0 })
        {
            if (blocks.Count == 0) blocks.Add(new JsonObject { ["type"] = "text", ["text"] = "" });
            return blocks;
        }

        foreach (var part in parts)
        {
            switch (part.Type)
            {
                case ContentPart.ImageType when DataUrl.TryParse(part.Url, out var mime, out var data):
                    blocks.Add(new JsonObject
                    {
                        ["type"] = "image",
                        ["source"] = new JsonObject
                        {
                            ["type"] = "base64",
                            ["media_type"] = mime,
                            ["data"] = data,
                        },
                    });
                    break;

                case ContentPart.TextType:
                    if (!string.IsNullOrWhiteSpace(part.Text))
                        blocks.Add(new JsonObject { ["type"] = "text", ["text"] = part.Text });
                    break;

                default:
                    blocks.Add(new JsonObject
                    {
                        ["type"] = "text",
                        ["text"] = $"（附件 {part.Name ?? part.Type} 无法随 Anthropic 请求上传，已忽略）",
                    });
                    break;
            }
        }

        return blocks;
    }

    private static JsonArray TranslateTools(JsonArray tools)
    {
        var arr = new JsonArray();
        foreach (var node in tools)
        {
            var fn = node?["function"] as JsonObject;
            if (fn is null) continue;
            arr.Add(new JsonObject
            {
                ["name"] = fn["name"]?.ToString() ?? "",
                ["description"] = fn["description"]?.ToString() ?? "",
                ["input_schema"] = fn["parameters"]?.DeepClone() ?? new JsonObject { ["type"] = "object" },
            });
        }
        return arr;
    }

    private static JsonObject ParseObject(string? json)
    {
        try { return JsonNode.Parse(json ?? "{}") as JsonObject ?? new JsonObject(); }
        catch { return new JsonObject(); }
    }

    private static async Task<ChatMessage> ReadOnceAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        var text = await resp.Content.ReadAsStringAsync(ct);
        var node = JsonNode.Parse(text) ?? throw new InvalidOperationException("模型返回了空响应");
        var blocks = node["content"] as JsonArray
                     ?? throw new InvalidOperationException($"响应缺少 content：{LlmErrors.Snip(text)}");

        return ToMessage(blocks);
    }

    private static ChatMessage ToMessage(JsonArray blocks)
    {
        var content = new StringBuilder();
        var calls = new List<ToolCall>();

        foreach (var node in blocks)
        {
            if (node is not JsonObject block) continue;
            switch (block["type"]?.ToString())
            {
                case "text":
                    content.Append(block["text"]?.ToString() ?? "");
                    break;
                case "tool_use":
                    calls.Add(new ToolCall
                    {
                        Id = block["id"]?.ToString() ?? "",
                        Type = "function",
                        Function = new FunctionCall
                        {
                            Name = block["name"]?.ToString() ?? "",
                            Arguments = (block["input"] as JsonObject)?.ToJsonString() ?? "{}",
                        },
                    });
                    break;
            }
        }

        return new ChatMessage
        {
            Role = "assistant",
            Content = content.Length > 0 ? content.ToString() : null,
            ToolCalls = calls.Count > 0 ? calls : null,
        };
    }

    private static async Task<ChatMessage> ReadStreamAsync(
        HttpResponseMessage resp, Action<string> onDelta, CancellationToken ct)
    {
        var content = new StringBuilder();
        var blocks = new Dictionary<int, (string Id, string Name, StringBuilder Json)>();

        await foreach (var line in SseReader.LinesAsync(resp, ct))
        {
            var payload = SseReader.Payload(line);
            if (payload.Length == 0) continue;

            JsonNode? chunk;
            try { chunk = JsonNode.Parse(payload); }
            catch (JsonException) { continue; }
            if (chunk is not JsonObject obj) continue;

            switch (obj["type"]?.ToString())
            {
                case "content_block_start" when obj["content_block"] is JsonObject start:
                {
                    var index = obj["index"]?.GetValue<int>() ?? 0;
                    if (start["type"]?.ToString() == "tool_use")
                        blocks[index] = (start["id"]?.ToString() ?? "", start["name"]?.ToString() ?? "", new StringBuilder());
                    break;
                }

                case "content_block_delta" when obj["delta"] is JsonObject delta:
                {
                    var index = obj["index"]?.GetValue<int>() ?? 0;
                    if (delta["type"]?.ToString() == "text_delta" && delta["text"]?.ToString() is { Length: > 0 } text)
                    {
                        content.Append(text);
                        onDelta(text);
                    }
                    else if (delta["type"]?.ToString() == "input_json_delta"
                             && delta["partial_json"]?.ToString() is { } fragment
                             && blocks.TryGetValue(index, out var entry))
                    {
                        entry.Json.Append(fragment);
                    }
                    break;
                }
            }
        }

        var message = new ChatMessage { Role = "assistant", Content = content.Length > 0 ? content.ToString() : null };
        if (blocks.Count > 0)
        {
            message.ToolCalls = blocks.OrderBy(kv => kv.Key).Select(kv => new ToolCall
            {
                Id = kv.Value.Id,
                Type = "function",
                Function = new FunctionCall
                {
                    Name = kv.Value.Name,
                    Arguments = kv.Value.Json.Length > 0 ? kv.Value.Json.ToString() : "{}",
                },
            }).ToList();
        }
        return message;
    }
}
