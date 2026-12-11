using System.Text.Json.Nodes;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services.Llm;

namespace AzCode.Desktop.Services;

/// <summary>
/// 模型路由：按当前账号的协议族选适配器。AgentRunner 只认 <see cref="ILlmClient"/>，不感知厂商。
/// </summary>
public sealed class LlmRouter : ILlmClient
{
    private readonly OpenAiCompatClient _openAi = new();
    private readonly AnthropicClient _anthropic = new();
    private readonly GeminiClient _gemini = new();

    public Task<ChatMessage> ChatAsync(
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct) => cfg.ActiveProvider().Kind switch
    {
        ProviderKind.Anthropic => _anthropic.ChatAsync(cfg, messages, tools, onDelta, ct),
        ProviderKind.Gemini => _gemini.ChatAsync(cfg, messages, tools, onDelta, ct),
        _ => _openAi.ChatAsync(cfg, messages, tools, onDelta, ct),
    };
}
