using System.Text.Json.Nodes;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services.Llm;

namespace AzCode.Desktop.Services;

/// <summary>
/// 模型路由桩：当前只有 OpenAI 兼容通道（DeepSeek 及任何同协议网关都走这里）。
/// providers 域接管后在此按 <see cref="AppConfig"/> 的提供商/模型选择分派，其他调用方无须改动。
/// </summary>
public sealed class LlmRouter : ILlmClient
{
    private readonly OpenAiCompatClient _openAi = new();

    public Task<ChatMessage> ChatAsync(
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct) =>
        _openAi.ChatAsync(cfg, messages, tools, onDelta, ct);
}
