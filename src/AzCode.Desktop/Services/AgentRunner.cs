using System.Text.Json.Nodes;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services.Llm;
using AzCode.Desktop.Services.Tools;

namespace AzCode.Desktop.Services;

/// <summary>
/// Agent 决策循环：读取本机桌面控件树 → 交给模型决策 → 执行鼠标/键盘/命令 → 回灌结果。
/// 工具与模型都通过扩展缝获取：工具由 <see cref="ToolRegistry"/> 反射组装，
/// 模型由 <see cref="ILlmClient"/> 调用（当前默认 OpenAI 兼容通道）。
/// </summary>
public sealed class AgentRunner
{
    private readonly AppConfig _cfg;
    private readonly ILlmClient _llm = new LlmRouter();

    /// <summary>工具列表只组装一次，顺序稳定以保住提示词前缀缓存。</summary>
    private static readonly JsonArray Tools = ToolRegistry.BuildTools();

    public event Action<string>? Log;

    /// <summary>结构化界面事件：驱动气泡、工具卡与「正在输入」状态。</summary>
    public event Action<AgentUiEvent>? UiEvent;

    public AgentRunner(AppConfig cfg)
    {
        _cfg = cfg;
    }

    public async Task RunAsync(string task, CancellationToken ct, IReadOnlyList<ContentPart>? userParts = null)
    {
        // 前缀稳定：第 0 条 system 为稳定人设，技能/插件/记忆等运行时上下文仅在变化时
        // 追加到历史末尾；历史 append-only，从而最大化提供商前缀缓存命中率。
        var history = ConversationStore.Load();
        var messages = PromptCache.Assemble(_cfg, history, task, userParts);
        var ctx = new ToolContext { Config = _cfg, Skills = new SkillStore() };

        try
        {
            for (var step = 1; _cfg.MaxSteps <= 0 || step <= _cfg.MaxSteps; step++)
            {
                ct.ThrowIfCancellationRequested();
                var limit = _cfg.MaxSteps <= 0 ? "∞" : _cfg.MaxSteps.ToString();
                Log?.Invoke($"[step {step}/{limit}] 请求模型…");
                UiEvent?.Invoke(new AgentUiEvent(AgentUiKind.Typing, ""));

                var msg = await _llm.ChatAsync(
                    _cfg,
                    messages,
                    Tools,
                    delta => UiEvent?.Invoke(new AgentUiEvent(AgentUiKind.AssistantDelta, delta)),
                    ct);
                messages.Add(msg);

                if (!string.IsNullOrWhiteSpace(msg.Content))
                {
                    UiEvent?.Invoke(new AgentUiEvent(AgentUiKind.Assistant, msg.Content!));
                }

                if (msg.ToolCalls is null || msg.ToolCalls.Count == 0)
                {
                    Log?.Invoke($"完成：{msg.Content}");
                    return;
                }

                foreach (var call in msg.ToolCalls)
                {
                    ct.ThrowIfCancellationRequested();
                    UiEvent?.Invoke(new AgentUiEvent(AgentUiKind.ToolStart, call.Function.Arguments, call.Function.Name));
                    var result = await ExecuteAsync(call, ctx, ct);
                    Log?.Invoke($"  {call.Function.Name} -> {Truncate(result, 500)}");
                    UiEvent?.Invoke(new AgentUiEvent(AgentUiKind.ToolEnd, result, call.Function.Name));
                    messages.Add(new ChatMessage
                    {
                        Role = "tool",
                        ToolCallId = call.Id,
                        Content = result,
                    });
                }
            }

            Log?.Invoke($"达到最大步数 {_cfg.MaxSteps}，停止。");
            UiEvent?.Invoke(new AgentUiEvent(AgentUiKind.System, $"达到最大步数 {_cfg.MaxSteps}，已停止。"));
        }
        finally
        {
            // 历史 append-only：仅去掉第 0 条稳定前缀，保留运行时 system 与全部对话。
            ConversationStore.Save(messages.Skip(1).ToList());
        }
    }

    private static async Task<string> ExecuteAsync(ToolCall call, ToolContext ctx, CancellationToken ct)
    {
        try
        {
            var module = ToolRegistry.Find(call.Function.Name);
            if (module is null) return ToolJson.Fail($"未知工具 {call.Function.Name}");
            var args = ToolJson.ParseArgs(call.Function.Arguments);
            return await module.ExecuteAsync(call.Function.Name, args, ctx, ct);
        }
        catch (Exception ex)
        {
            return ToolJson.Fail(ex.Message);
        }
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";
}
