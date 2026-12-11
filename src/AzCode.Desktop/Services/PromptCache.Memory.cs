namespace AzCode.Desktop.Services;

/// <summary>
/// 运行时记忆上下文钩子（桩）。sessions / 记忆域在此实现：
/// 读取已保存的记忆条目并渲染成一段文本，注入 PromptCache.RuntimeContext() 的末尾。
/// 返回空字符串表示不注入，现有行为与改造前完全一致。
/// </summary>
public static partial class PromptCache
{
    private static partial string MemoryContext() => "";
}
