using System.Text.Json.Nodes;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>
/// LLM 客户端扩展缝：所有模型调用都经过本接口，AgentRunner 不感知具体提供商。
/// providers 域可以新增实现（Anthropic、Gemini…）并在 <see cref="LlmRouter"/> 里按配置路由。
/// </summary>
public interface ILlmClient
{
    /// <summary>发起一次对话请求（含工具定义）。</summary>
    /// <param name="messages">完整消息列表，实现方负责翻译成自家请求体。</param>
    /// <param name="tools">OpenAI function 格式的工具定义。</param>
    /// <param name="onDelta">流式文本增量回调；非流式实现可忽略。</param>
    Task<ChatMessage> ChatAsync(
        AppConfig cfg,
        List<ChatMessage> messages,
        JsonArray tools,
        Action<string>? onDelta,
        CancellationToken ct);
}
