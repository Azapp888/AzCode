using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Controls;

/// <summary>
/// 输入区附件条：选文件/接收拖放，显示缩略图胶囊，发送时由 Collect 一次取走并清空。
/// 解析错误通过 <see cref="Notice"/> 用中文回给聊天页，不静默丢附件。
/// </summary>
public partial class AttachmentBar : UserControl
{
    private readonly ObservableCollection<AttachmentItem> _items = new();

    /// <summary>需要提示给用户的中文信息（文件过大、无法解析等）。</summary>
    public event Action<string>? Notice;

    public AttachmentBar()
    {
        InitializeComponent();
        Chips.ItemsSource = _items;
        // 模型不支持多模态、打开附件失败等全局提示，一律转成本条的中文提示。
        AttachmentStore.Notice += text => Notice?.Invoke(text);
    }

    public IReadOnlyList<AttachmentItem> Items => _items;

    /// <summary>添加一批文件（拖放、粘贴、文件选择器都走这里）。</summary>
    public void AddFiles(IEnumerable<string> paths)
    {
        var limit = Math.Max(1, App.Config.MaxAttachments);
        foreach (var path in paths)
        {
            if (_items.Count >= limit)
            {
                Notice?.Invoke($"附件最多 {limit} 个，其余已忽略。");
                break;
            }

            if (_items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) continue;

            var item = AttachmentStore.TryLoad(path, out var error);
            if (item is null)
            {
                if (error is not null) Notice?.Invoke(error);
                continue;
            }

            _items.Add(item);
            if (item.Unreadable)
                Notice?.Invoke($"「{item.Name}」读不出正文（文件可能损坏或已加密），已按文件名说明随消息发送。");
            else if (item.Kind == AttachmentKind.Other)
                Notice?.Invoke($"「{item.Name}」不是可读的文本/图片/音频，已按文件说明发送。");
        }
    }

    /// <summary>取走当前附件并清空：返回附件本体（给气泡用）与组装好的请求内容。</summary>
    public (IReadOnlyList<AttachmentItem> Items, List<ContentPart> Parts, string TextSuffix) Collect()
    {
        var items = _items.ToList();
        _items.Clear();

        if (items.Count == 0) return (items, new List<ContentPart>(), "");

        var (parts, suffix) = AttachmentStore.Build(items);
        return (items, parts, suffix);
    }

    private void BtnAttach_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择附件",
            Multiselect = true,
            Filter = "全部支持的格式|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.wav;*.mp3;*.m4a;*.ogg;*.flac;*.aac;" +
                     "*.pdf;*.docx;*.xlsx;*.pptx;*.txt;*.md;*.json;*.xml;*.yml;*.yaml;*.csv;*.log;" +
                     "*.cs;*.js;*.ts;*.py;*.java;*.kt;*.go;*.rs;*.c;*.h;*.cpp;*.sh;*.ps1;*.sql;*.html;*.css" +
                     "|图片|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp" +
                     "|文档|*.pdf;*.docx;*.xlsx;*.pptx" +
                     "|音频|*.wav;*.mp3;*.m4a;*.ogg;*.flac;*.aac" +
                     "|所有文件|*.*",
        };

        if (dialog.ShowDialog() != true) return;
        AddFiles(dialog.FileNames);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AttachmentItem item }) _items.Remove(item);
    }
}
