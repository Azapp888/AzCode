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

    /// <summary>
    /// Ctrl+V 粘贴剪贴板里的图片（截图）：只有剪贴板里没有可粘贴文本时才拦截，
    /// 否则让文本框照常粘贴文字，避免抢掉普通文本粘贴。
    /// </summary>
    private void Root_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (!Clipboard.ContainsImage()) return;
        if (Keyboard.FocusedElement is TextBox && Clipboard.ContainsText()) return;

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
