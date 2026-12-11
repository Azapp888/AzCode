using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AzCode.Desktop.Models;

/// <summary>OpenAI 兼容的对话消息。</summary>
public sealed class ChatMessage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [JsonPropertyName("role")] public string Role { get; set; } = "user";

    [JsonPropertyName("content")] public string? Content { get; set; }

    [JsonPropertyName("tool_calls")] public List<ToolCall>? ToolCalls { get; set; }

    [JsonPropertyName("tool_call_id")] public string? ToolCallId { get; set; }

    /// <summary>
    /// 多模态内容块；为空或全文本时不参与线格式，请求体与纯文本路径完全一致。
    /// 需要持久化的域请自行落盘（当前 conversation.json 只存 Content）。
    /// </summary>
    [JsonIgnore] public List<ContentPart>? ContentParts { get; set; }

    /// <summary>拼装成 OpenAI 兼容的请求消息体。</summary>
    public JsonObject ToWire()
    {
        var wire = new JsonObject { ["role"] = Role };

        var parts = ContentParts;
        if (parts is { Count: > 0 } && parts.Any(p => !p.IsText))
        {
            wire["content"] = new JsonArray(parts.Select(p => (JsonNode)p.ToWire()).ToArray());
        }
        else
        {
            // 全文本：与改造前一致，content 就是字符串；ContentParts 只作为文本的回退来源。
            var text = Content ?? (parts is { Count: > 0 }
                ? string.Join("\n", parts.Where(p => p.IsText).Select(p => p.Text ?? ""))
                : null);
            if (text is not null) wire["content"] = text;
        }

        if (ToolCalls is { Count: > 0 })
            wire["tool_calls"] = JsonSerializer.SerializeToNode(ToolCalls, Options);
        if (ToolCallId is not null) wire["tool_call_id"] = ToolCallId;

        return wire;
    }
}

public sealed class ToolCall
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";

    [JsonPropertyName("type")] public string Type { get; set; } = "function";

    [JsonPropertyName("function")] public FunctionCall Function { get; set; } = new();
}

public sealed class FunctionCall
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";

    [JsonPropertyName("arguments")] public string Arguments { get; set; } = "{}";
}
