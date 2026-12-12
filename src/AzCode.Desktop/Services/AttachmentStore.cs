using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services.TextExtract;

namespace AzCode.Desktop.Services;

/// <summary>
/// 附件加载与消息组装：识别类型、生成缩略图、抽取文档正文、把图片/音频编码成 data URL。
/// 所有失败都返回中文原因，不抛异常（界面层负责提示）。
/// </summary>
public static class AttachmentStore
{
    /// <summary>图片/音频内联上限：base64 会再涨 ~33%，超过就只留文件说明。</summary>
    private const long InlineMaxBytes = 8L * 1024 * 1024;

    private static readonly Dictionary<string, string> Mimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".bmp"] = "image/bmp",
        [".webp"] = "image/webp",
        [".wav"] = "audio/wav",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".ogg"] = "audio/ogg",
        [".flac"] = "audio/flac",
        [".aac"] = "audio/aac",
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".txt"] = "text/plain",
        [".md"] = "text/markdown",
        [".json"] = "application/json",
    };

    private static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    private static readonly HashSet<string> AudioExt = new(StringComparer.OrdinalIgnoreCase)
        { ".wav", ".mp3", ".m4a", ".ogg", ".flac", ".aac" };

    private static readonly HashSet<string> DocExt = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".docx", ".xlsx", ".pptx" };

    public static string Dir => Path.Combine(AppConfig.ConfigDir, "attachments");

    /// <summary>
    /// 界面提示通道：打开附件失败等由这里回给聊天页气泡。
    /// AttachmentBar 在构造时转成自己的 Notice 事件（页面单实例，不做退订）。
    /// </summary>
    public static event Action<string>? Notice;

    public static void Notify(string text) => Notice?.Invoke(text);

    /// <summary>用系统默认程序打开附件（消息气泡点击）。</summary>
    public static bool OpenFile(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Notify($"无法打开「{Path.GetFileName(path)}」：{ex.Message}");
            return false;
        }
    }

    /// <summary>把剪贴板里的位图存成 png 临时文件（粘贴截图用）。</summary>
    public static string? SaveClipboardImage(BitmapSource image)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var path = Path.Combine(Dir, $"paste-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(path);
            encoder.Save(stream);
            return path;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>读取一个文件为附件；失败返回 null 并给出中文原因。</summary>
    public static AttachmentItem? TryLoad(string path, out string? error)
    {
        error = null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                error = $"找不到文件：{Path.GetFileName(path)}";
                return null;
            }
            if (info.Length == 0)
            {
                error = $"「{info.Name}」是空文件，已跳过。";
                return null;
            }
            if (info.Length > App.Config.MaxAttachmentBytes)
            {
                error = $"「{info.Name}」超过 {App.Config.MaxAttachmentBytes / 1024 / 1024}MB，已跳过。";
                return null;
            }

            var ext = info.Extension;
            var mime = Mimes.TryGetValue(ext, out var known) ? known : "application/octet-stream";

            var kind = ImageExt.Contains(ext) ? AttachmentKind.Image
                : AudioExt.Contains(ext) ? AttachmentKind.Audio
                : DocExt.Contains(ext) ? AttachmentKind.Document
                : DocumentText.TextExtensions.Contains(ext) ? AttachmentKind.Text
                : AttachmentKind.Other;

            string? text = null;
            var truncated = false;
            BitmapSource? thumbnail = null;
            string? dataUrl = null;
            var pixelWidth = 0;
            var pixelHeight = 0;
            string? unreadable = null;

            if (kind == AttachmentKind.Image)
            {
                thumbnail = MakeThumbnail(path, out var size);
                pixelWidth = size.Width;
                pixelHeight = size.Height;
                dataUrl = info.Length <= InlineMaxBytes ? ToDataUrl(path, mime) : null;
            }
            else if (kind == AttachmentKind.Audio)
            {
                dataUrl = info.Length <= InlineMaxBytes ? ToDataUrl(path, mime) : null;
            }
            else
            {
                text = DocumentText.Extract(path, out truncated, out unreadable);
                if (text is null) kind = AttachmentKind.Other;
            }

            return new AttachmentItem
            {
                Path = info.FullName,
                Name = info.Name,
                SizeBytes = info.Length,
                MimeType = mime,
                Kind = kind,
                Thumbnail = thumbnail,
                Text = text,
                Truncated = truncated,
                Unreadable = unreadable is not null,
                DataUrl = dataUrl,
                PixelWidth = pixelWidth,
                PixelHeight = pixelHeight,
            };
        }
        catch (Exception ex)
        {
            error = $"无法读取「{Path.GetFileName(path)}」：{ex.Message}";
            return null;
        }
    }

    /// <summary>组成本轮请求：图片/音频 → ContentPart，文档 → 拼进提示词文本。</summary>
    public static (List<ContentPart> Parts, string TextSuffix) Build(IReadOnlyList<AttachmentItem> items)
    {
        var parts = new List<ContentPart>();
        var sb = new StringBuilder();

        foreach (var item in items)
        {
            switch (item.Kind)
            {
                case AttachmentKind.Image when item.DataUrl is not null:
                    parts.Add(new ContentPart
                    {
                        Type = ContentPart.ImageType,
                        Url = item.DataUrl,
                        MimeType = item.MimeType,
                        Name = item.Name,
                        // 摘要随块带上（尺寸/大小），文件名之外的信息不丢。
                        Text = item.SummaryLabel,
                    });
                    break;

                case AttachmentKind.Audio when item.DataUrl is not null:
                    parts.Add(new ContentPart
                    {
                        Type = ContentPart.AudioType,
                        Url = item.DataUrl,
                        MimeType = item.MimeType,
                        Name = item.Name,
                        Text = item.SummaryLabel,
                    });
                    break;

                case AttachmentKind.Image:
                case AttachmentKind.Audio:
                    sb.Append("\n\n【附件：").Append(item.Name).Append("（").Append(item.SummaryLabel)
                      .Append("，超出内联上限未随请求发送，仅作文字说明）】");
                    break;

                default:
                    if (!string.IsNullOrWhiteSpace(item.Text))
                    {
                        sb.Append("\n\n【附件：").Append(item.Name).Append("】\n").Append(item.Text);
                    }
                    else
                    {
                        sb.Append("\n\n【附件：").Append(item.Name).Append("（").Append(item.SizeLabel)
                          .Append("，无法读取正文，仅作文件名说明）】");
                    }
                    break;
            }
        }

        if (parts.Count > 0)
            sb.Append("\n\n（本轮另有 ").Append(parts.Count)
              .Append(" 个图片/音频作为多模态内容发送；当前模型不支持时会自动降级为文字说明。）");

        return (parts, sb.ToString());
    }

    /// <summary>按原始像素尺寸生成缩略图（长边 96px），顺带把原图宽高带出去给文字说明用。</summary>
    private static BitmapSource? MakeThumbnail(string path, out (int Width, int Height) size)
    {
        size = default;
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            size = (frame.PixelWidth, frame.PixelHeight);

            var scale = 96.0 / Math.Max(frame.PixelWidth, frame.PixelHeight);
            BitmapSource thumb = scale < 1
                ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                : frame;
            thumb.Freeze();
            return thumb;
        }
        catch
        {
            return null;
        }
    }

    private static string ToDataUrl(string path, string mime)
    {
        var bytes = File.ReadAllBytes(path);
        return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }
}
