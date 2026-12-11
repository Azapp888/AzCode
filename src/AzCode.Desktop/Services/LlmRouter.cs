using System.Text.Json.Nodes;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services.Llm;

namespace AzCode.Desktop.Services;

/// <summary>
/// 模型路由：按当前账号的协议族选适配器。AgentRunner 只认 <see cref="ILlmClient"/>，不感知厂商。
/// 另外兜一层「模型不吃多模态」的降级：去掉图片/音频附件重试一次，并让用户看见附件被忽略。
/// </summary>
public sealed class LlmRouter : ILlmClient
{
    private readonly OpenAiCompatClient _openAi = new();
    private readonly AnthropicClient _anthropic = new();
    private readonly GeminiClient _gemini = new();

    public async Task<ChatMessage> ChatAsync(
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct)
    {
        var kind = cfg.ActiveProvider().Kind;
        try
        {
            return await SendAsync(kind, cfg, messages, tools, onDelta, ct);
        }
        catch (LlmException ex) when (
            ex.StatusCode is 400 or 422 && MediaCount(messages) > 0 && RejectsMedia(ex.Message))
        {
            // 纯增量降级：只这一次、只在这一层，成功路径与提示词前缀都不变。
            var count = MediaCount(messages);
            var notice = $"当前模型不支持图片/音频输入，已忽略 {count} 个附件继续。";
            RuntimeLog.Warn($"模型网关拒绝多模态输入，去附件重试：{count} 个 · {ex.Message}");
            onDelta?.Invoke(notice + "\n");
            return await SendAsync(kind, cfg, TextOnly(messages), tools, onDelta, ct);
        }
    }

    private Task<ChatMessage> SendAsync(
        ProviderKind kind,
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct) => kind switch
    {
        ProviderKind.Anthropic => _anthropic.ChatAsync(cfg, messages, tools, onDelta, ct),
        ProviderKind.Gemini => _gemini.ChatAsync(cfg, messages, tools, onDelta, ct),
        _ => _openAi.ChatAsync(cfg, messages, tools, onDelta, ct),
    };

    /// <summary>本轮消息里挂了多少个非文本块。</summary>
    private static int MediaCount(List<ChatMessage> messages) =>
        messages.Sum(m => m.ContentParts?.Count(p => !p.IsText) ?? 0);

    /// <summary>网关错误信息是否在抱怨多模态字段。</summary>
    private static bool RejectsMedia(string message)
    {
        string[] keys =
        {
            "image", "audio", "vision", "multimodal", "multi-modal",
            "图片", "图像", "音频", "多模态", "不支持该内容",
        };
        return keys.Any(k => message.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>复制一份只带文本的消息（不改原列表，避免污染调用方的历史与前缀缓存）。</summary>
    private static List<ChatMessage> TextOnly(List<ChatMessage> messages) => messages
        .Select(m => new ChatMessage
        {
            Role = m.Role,
            Content = m.Content ?? (m.ContentParts is { Count: > 0 }
                ? string.Join("\n", m.ContentParts.Where(p => p.IsText).Select(p => p.Text ?? ""))
                : null),
            ToolCalls = m.ToolCalls,
            ToolCallId = m.ToolCallId,
            ContentParts = null,
        })
        .ToList();
}
