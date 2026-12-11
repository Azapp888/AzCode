namespace AzCode.Desktop.Models;

/// <summary>附件相关配置（attach 域）。</summary>
public sealed partial class AppConfig
{
    /// <summary>单个附件大小上限（字节），默认 50MB。</summary>
    public long MaxAttachmentBytes { get; set; } = 50L * 1024 * 1024;

    /// <summary>单条消息的附件数量上限。</summary>
    public int MaxAttachments { get; set; } = 10;
}
