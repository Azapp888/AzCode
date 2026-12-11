using System.Text;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services;

/// <summary>
/// 长上下文折叠：历史超过阈值时，把较早的部分折叠成一条摘要 system 消息，只压一次。
/// 摘要用本地摘录生成（不额外调模型），既省钱也不会因为摘要请求失败卡住任务。
/// </summary>
public static class ContextCompressor
{
    public const string Marker = "【历史摘要】";

    /// <summary>超过 <paramref name="threshold"/> 条时折叠，保底最近 <paramref name="keepRecent"/> 条原文。</summary>
    public static List<ChatMessage> Compress(List<ChatMessage> history, int threshold, int keepRecent)
    {
        if (history.Count <= threshold) return history;

        // 已经压过（摘要还在且没被裁掉）就不再压第二次。
        if (history.Any(IsSummary)) return history;

        var keep = Math.Clamp(keepRecent, 2, history.Count);
        var cut = history.Count - keep;

        // 从 user 消息处切，保证 assistant.tool_calls 与 tool 结果不被拆开。
        while (cut < history.Count && history[cut].Role != "user") cut++;
        if (cut <= 0 || cut >= history.Count) return history;

        var result = new List<ChatMessage>
        {
            new() { Role = "system", Content = Marker + Summarize(history.Take(cut).ToList()) },
        };
        result.AddRange(history.Skip(cut));
        return result;
    }

    public static bool IsSummary(ChatMessage message) =>
        message.Role == "system" && message.Content is { } text && text.StartsWith(Marker, StringComparison.Ordinal);

    private static string Summarize(List<ChatMessage> messages)
    {
        var users = messages
            .Where(m => m.Role == "user" && !string.IsNullOrWhiteSpace(m.Content))
            .Select(m => OneLine(m.Content!))
            .Where(t => t.Length > 0)
            .ToList();

        var toolNames = messages
            .Where(m => m.Role == "assistant")
            .SelectMany(m => m.ToolCalls ?? new List<ToolCall>())
            .Select(c => c.Function.Name)
            .Distinct()
            .ToList();

        var sb = new StringBuilder();
        sb.Append($"此前 {messages.Count} 条对话已折叠。");
        if (users.Count > 0)
            sb.Append("用户先后要求：").Append(string.Join("；", users.TakeLast(6))).Append('。');
        if (toolNames.Count > 0)
            sb.Append("期间用到的工具：").Append(string.Join("、", toolNames)).Append('。');
        return sb.ToString();
    }

    private static string OneLine(string text)
    {
        var line = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return line.Length <= 40 ? line : line[..40] + "…";
    }
}
