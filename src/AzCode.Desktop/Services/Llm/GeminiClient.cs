using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>
/// Google Gemini generateContent 协议适配器：systemInstruction / contents / functionDeclarations，
/// 流式走 :streamGenerateContent?alt=sse。图片与音频用 inlineData 内联。
/// </summary>
public sealed class GeminiClient : ILlmClient
{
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

        try
        {
            return await RunAsync(cfg, provider, messages, tools, onDelta, withThinking: true, ct);
        }
        catch (LlmException ex) when (ex.StatusCode is 400 or 422 && ThinkingParams.RejectsThinking(provider, ex.Message))
        {
            // 老模型不支持 thinkingConfig：去掉再试一次。
            try
            {
                return await RunAsync(cfg, provider, messages, tools, onDelta, withThinking: false, ct);
            }
            catch (LlmException again) when (again.StatusCode is 400 or 422 && tools.Count > 0)
            {
                return await WithoutToolsAsync(cfg, provider, messages, onDelta, ct);
            }
        }
        catch (LlmException ex) when (ex.StatusCode is 400 or 422 && tools.Count > 0 && LooksLikeToolRejection(ex.Message))
        {
            // 该模型不支持 functionDeclarations：退回纯文本对话并明确提示，别让任务卡死。
            return await WithoutToolsAsync(cfg, provider, messages, onDelta, ct);
        }
    }

    private static async Task<ChatMessage> WithoutToolsAsync(
        AppConfig cfg,
        ProviderAccount provider,
        List<ChatMessage> messages,
        Action<string>? onDelta,
        CancellationToken ct)
    {
        var reply = await RunAsync(cfg, provider, messages, new JsonArray(), onDelta, withThinking: false, ct);
        var notice = "（当前 Gemini 模型不支持工具调用，已按纯文本对话处理，无法执行本机操作）";
        reply.Content = string.IsNullOrWhiteSpace(reply.Content) ? notice : $"{notice}\n\n{reply.Content}";
        return reply;
    }

    private static bool LooksLikeToolRejection(string message)
    {
        string[] keys = { "tool", "function", "declaration", "unsupported", "not supported", "unknown field" };
        return keys.Any(k => message.Contains(k, StringComparison.OrdinalIgnoreCase));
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
        var body = BuildBody(cfg, messages, tools, withThinking);

        var model = ModelId(cfg, provider);
        var suffix = stream ? ":streamGenerateContent?alt=sse&key=" : ":generateContent?key=";
        var url = $"{BaseOf(provider)}/v1beta/models/{model}{suffix}{Uri.EscapeDataString(provider.ApiKey)}";

        using var req = new HttpRequestMessage(HttpMethod.Post, url);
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

    private static string BaseOf(ProviderAccount provider) =>
        string.IsNullOrWhiteSpace(provider.BaseUrl)
            ? "https://generativelanguage.googleapis.com"
            : provider.BaseUrl.TrimEnd('/');

    private static string ModelId(AppConfig cfg, ProviderAccount provider)
    {
        var model = !string.IsNullOrWhiteSpace(cfg.Model) ? cfg.Model
            : !string.IsNullOrWhiteSpace(provider.Model) ? provider.Model
            : "gemini-2.5-flash";
        return model.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? model[7..] : model;
    }

    private static JsonObject BuildBody(
        AppConfig cfg, List<ChatMessage> messages, JsonArray tools, bool withThinking)
    {
        var system = new StringBuilder();
        var toolNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var message in messages)
            foreach (var call in message.ToolCalls ?? new List<ToolCall>())
                toolNames[call.Id] = call.Function.Name;

        var contents = new JsonArray();
        foreach (var message in messages)
        {
            switch (message.Role)
            {
                case "system":
                    if (!string.IsNullOrWhiteSpace(message.Content)) system.AppendLine(message.Content);
                    break;

                case "assistant":
                {
                    var parts = new JsonArray();
                    if (!string.IsNullOrWhiteSpace(message.Content))
                        parts.Add(new JsonObject { ["text"] = message.Content });
                    foreach (var call in message.ToolCalls ?? new List<ToolCall>())
                        parts.Add(new JsonObject
                        {
                            ["functionCall"] = new JsonObject
                            {
                                ["name"] = call.Function.Name,
                                ["args"] = ParseObject(call.Function.Arguments),
                            },
                        });
                    if (parts.Count > 0)
                        contents.Add(new JsonObject { ["role"] = "model", ["parts"] = parts });
                    break;
                }

                case "tool":
                {
                    var name = message.ToolCallId is not null && toolNames.TryGetValue(message.ToolCallId, out var n)
                        ? n
                        : "tool";
                    contents.Add(new JsonObject
                    {
                        ["role"] = "user",
                        ["parts"] = new JsonArray(new JsonObject
                        {
                            ["functionResponse"] = new JsonObject
                            {
                                ["name"] = name,
                                ["response"] = new JsonObject { ["result"] = message.Content ?? "" },
                            },
                        }),
                    });
                    break;
                }

                default:
                    contents.Add(new JsonObject { ["role"] = "user", ["parts"] = UserParts(message) });
                    break;
            }
        }

        var generationConfig = new JsonObject { ["temperature"] = cfg.Temperature };
        if (withThinking)
            generationConfig["thinkingConfig"] = new JsonObject
            {
                ["thinkingBudget"] = ThinkingParams.GeminiBudget(cfg.Thinking),
            };

        var body = new JsonObject
        {
            ["contents"] = contents,
            ["generationConfig"] = generationConfig,
        };
        if (system.Length > 0)
            body["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = system.ToString().TrimEnd() }),
            };
        if (tools.Count > 0) body["tools"] = TranslateTools(tools);
        return body;
    }

    private static JsonArray UserParts(ChatMessage message)
    {
        var parts = new JsonArray();

        // 正文先落一个 text part：带图片时也不能丢提示词。
        if (!string.IsNullOrWhiteSpace(message.Content))
            parts.Add(new JsonObject { ["text"] = message.Content });

        if (message.ContentParts is not { Count: > 0 })
        {
            if (parts.Count == 0) parts.Add(new JsonObject { ["text"] = "" });
            return parts;
        }

        foreach (var part in message.ContentParts)
        {
            if (part.IsText)
            {
                if (!string.IsNullOrWhiteSpace(part.Text))
                    parts.Add(new JsonObject { ["text"] = part.Text });
            }
            else if (DataUrl.TryParse(part.Url, out var mime, out var data))
            {
                parts.Add(new JsonObject
                {
                    ["inlineData"] = new JsonObject { ["mimeType"] = mime, ["data"] = data },
                });
            }
            else
            {
                parts.Add(new JsonObject
                {
                    ["text"] = $"（附件 {part.Name ?? part.Type} 无法上传，已忽略）",
                });
            }
        }
        return parts;
    }

    private static JsonArray TranslateTools(JsonArray tools)
    {
        var declarations = new JsonArray();
        foreach (var node in tools)
        {
            var fn = node?["function"] as JsonObject;
            if (fn is null) continue;
            declarations.Add(new JsonObject
            {
                ["name"] = fn["name"]?.ToString() ?? "",
                ["description"] = fn["description"]?.ToString() ?? "",
                ["parameters"] = fn["parameters"]?.DeepClone() ?? new JsonObject { ["type"] = "object" },
            });
        }
        return new JsonArray(new JsonObject { ["functionDeclarations"] = declarations });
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
        var parts = node["candidates"]?[0]?["content"]?["parts"] as JsonArray
                    ?? throw new InvalidOperationException($"响应缺少 candidates：{LlmErrors.Snip(text)}");
        return ToMessage(parts);
    }

    private static ChatMessage ToMessage(JsonArray parts)
    {
        var content = new StringBuilder();
        var calls = new List<ToolCall>();

        foreach (var node in parts)
        {
            if (node is not JsonObject part) continue;
            if (part["text"]?.ToString() is { Length: > 0 } text) content.Append(text);
            if (part["functionCall"] is JsonObject call)
                calls.Add(new ToolCall
                {
                    Id = $"gemini_{calls.Count}",
                    Type = "function",
                    Function = new FunctionCall
                    {
                        Name = call["name"]?.ToString() ?? "",
                        Arguments = (call["args"] as JsonObject)?.ToJsonString() ?? "{}",
                    },
                });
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
        var calls = new List<ToolCall>();

        await foreach (var line in SseReader.LinesAsync(resp, ct))
        {
            var payload = SseReader.Payload(line);
            if (payload.Length == 0) continue;

            JsonNode? chunk;
            try { chunk = JsonNode.Parse(payload); }
            catch (JsonException) { continue; }

            if (chunk?["candidates"]?[0]?["content"]?["parts"] is not JsonArray parts) continue;
            foreach (var node in parts)
            {
                if (node is not JsonObject part) continue;
                if (part["text"]?.ToString() is { Length: > 0 } text)
                {
                    content.Append(text);
                    onDelta(text);
                }
                else if (part["functionCall"] is JsonObject call)
                {
                    calls.Add(new ToolCall
                    {
                        Id = $"gemini_{calls.Count}",
                        Type = "function",
                        Function = new FunctionCall
                        {
                            Name = call["name"]?.ToString() ?? "",
                            Arguments = (call["args"] as JsonObject)?.ToJsonString() ?? "{}",
                        },
                    });
                }
            }
        }

        var message = new ChatMessage { Role = "assistant", Content = content.Length > 0 ? content.ToString() : null };
        if (calls.Count > 0) message.ToolCalls = calls;
        return message;
    }
}
