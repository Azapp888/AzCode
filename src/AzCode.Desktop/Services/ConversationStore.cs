using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services;

/// <summary>
/// AgentRunner 使用的会话历史入口。多会话由 <see cref="SessionStore"/> 承载，
/// 这里只做「当前会话」的门面，并在写入时做一次长上下文折叠。
/// </summary>
public static class ConversationStore
{
    public static List<ChatMessage> Load() => SessionStore.LoadMessages(SessionStore.CurrentId);

    public static void Save(List<ChatMessage> history)
    {
        var compressed = ContextCompressor.Compress(history, App.Config.CompressThreshold, App.Config.KeepRecent);
        SessionStore.SaveMessages(SessionStore.CurrentId, compressed);
    }

    /// <summary>清空当前会话历史（不清除会话本身）。</summary>
    public static void Clear() => SessionStore.ClearCurrent();
}
