using System.Windows.Media.Imaging;

namespace AzCode.Desktop.Models;

public enum AttachmentKind
{
    Image,
    Audio,
    Document,
    Text,
    Other,
}

/// <summary>
/// 一个待发送/已发送的附件：类型、缩略图、抽取出的文本都在这里。
/// 图片/音频额外生成 data URL 交给模型层翻译成各家 content part。
/// </summary>
public sealed class AttachmentItem
{
    public string Path { get; init; } = "";

    public string Name { get; init; } = "";

    public long SizeBytes { get; init; }

    public string MimeType { get; init; } = "application/octet-stream";

    public AttachmentKind Kind { get; init; }

    /// <summary>图片缩略图（已 Freeze，可跨线程绑定）。</summary>
    public BitmapSource? Thumbnail { get; init; }

    /// <summary>文档/文本抽取出的正文；图片音频为 null。</summary>
    public string? Text { get; init; }

    /// <summary>文本是否被截断。</summary>
    public bool Truncated { get; init; }

    /// <summary>文档结构损坏/加密读不出正文（界面据此给中文提示）。</summary>
    public bool Unreadable { get; init; }

    /// <summary>data URL（图片/音频），供 ContentPart 使用。</summary>
    public string? DataUrl { get; init; }

    /// <summary>图片原始像素宽（非图片为 0）。</summary>
    public int PixelWidth { get; init; }

    /// <summary>图片原始像素高（非图片为 0）。</summary>
    public int PixelHeight { get; init; }

    /// <summary>无缩略图时显示的角标文字，如 PDF、DOCX。</summary>
    public string IconLabel => Kind switch
    {
        AttachmentKind.Image => "IMG",
        AttachmentKind.Audio => "AUD",
        _ => System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant() is { Length: > 0 and <= 4 } ext
            ? ext
            : "FILE",
    };

    public string SizeLabel => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} B",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0.#} KB",
        _ => $"{SizeBytes / 1024.0 / 1024.0:0.#} MB",
    };

    public string DetailLabel => $"{SizeLabel}" + (Truncated ? " · 内容已截断" : "");

    /// <summary>类型名（SummaryLabel 的兜底分支用；气泡卡片第二行只显示大小，改为 DetailLabel）。</summary>
    public string TypeLabel => Kind switch
    {
        AttachmentKind.Image => "图片",
        AttachmentKind.Audio => "音频",
        _ => System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant() is { Length: > 0 } ext
            ? ext + " 文件"
            : "文件",
    };

    /// <summary>
    /// 一句话摘要（类型 + 尺寸 + 大小）：图片/音频发给视觉模型时随 ContentPart 带过去，
    /// 文件名之外的信息（原图尺寸等）不丢；超出内联上限时也用它作为文字说明。
    /// </summary>
    public string SummaryLabel => Kind switch
    {
        AttachmentKind.Image when PixelWidth > 0 => $"图片 {PixelWidth}×{PixelHeight}，{SizeLabel}",
        AttachmentKind.Image => $"图片，{SizeLabel}",
        AttachmentKind.Audio => $"音频 {System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant()}，{SizeLabel}",
        _ => $"{TypeLabel}，{SizeLabel}",
    };
}
