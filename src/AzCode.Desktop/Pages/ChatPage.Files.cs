using System.Windows;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 附件/多模态域的文件拖放扩展点。
/// ChatPage.xaml.cs 只负责把 DataFormats.FileDrop 取出来交给本钩子，
/// 附件域在这里做解析（图片/PDF/文本）与 ContentPart 组装。
/// </summary>
public partial class ChatPage
{
    partial void OnFilesDropped(IReadOnlyList<string> paths);

    partial void OnFilesDropped(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        Add(new Models.ChatItem
        {
            Kind = Models.ChatKind.System,
            Text = paths.Count == 1
                ? $"已接收文件：{System.IO.Path.GetFileName(paths[0])}（附件解析即将上线）"
                : $"已接收 {paths.Count} 个文件（附件解析即将上线）",
        });
    }
}
