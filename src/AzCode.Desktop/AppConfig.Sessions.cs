namespace AzCode.Desktop.Models;

/// <summary>
/// 会话与记忆的配置项（sessions 域）。
/// </summary>
public sealed partial class AppConfig
{
    /// <summary>长期记忆总开关。</summary>
    public bool MemoryEnabled { get; set; } = true;

    /// <summary>历史超过多少条时折叠成一条摘要。</summary>
    public int CompressThreshold { get; set; } = 24;

    /// <summary>折叠时保留的最近条数（原文）。</summary>
    public int KeepRecent { get; set; } = 8;
}
