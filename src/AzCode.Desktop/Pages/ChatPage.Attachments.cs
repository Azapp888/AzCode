using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 附件域扩展点：拖放、粘贴截图都落到 AttachmentBar；
/// 发送时的 ContentPart 组装在 ChatPage.Send 里通过 AttachmentBar.Collect 完成。
/// </summary>
public partial class ChatPage
{
    partial void OnFilesDropped(IReadOnlyList<string> paths);

    partial void OnFilesDropped(IReadOnlyList<string> paths) => AttachBar.AddFiles(paths);

    /// <summary>Ctrl+V 粘贴剪贴板里的图片；文本框内的普通文本粘贴不拦截。</summary>
    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is TextBox) return;
        if (!Clipboard.ContainsImage()) return;

        var image = Clipboard.GetImage();
        if (image is null) return;

        var path = AttachmentStore.SaveClipboardImage(image);
        if (path is null)
        {
            Add(new ChatItem { Kind = ChatKind.System, Text = "剪贴板图片保存失败，已忽略。" });
            return;
        }

        AttachBar.AddFiles(new[] { path });
        e.Handled = true;
    }
}
