namespace AzCode.Desktop.Services;

/// <summary>
/// 运行时记忆上下文钩子：记忆域在这里把已保存的记忆渲染成一段文本，
/// 注入 PromptCache.RuntimeContext() 的末尾（内容不变不会重复追加）。
/// </summary>
public static partial class PromptCache
{
    private static partial string MemoryContext() => MemoryStore.RenderForPrompt();
}
