using System.Windows.Controls;
using System.Windows.Input;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Controls;

/// <summary>消息气泡里的附件卡：点击用系统默认程序打开（失败走 AttachmentStore.Notice 回中文提示）。</summary>
public partial class AttachmentCard : UserControl
{
    public AttachmentCard() => InitializeComponent();

    private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not AttachmentItem { Path.Length: > 0 } item) return;
        e.Handled = true;
        AttachmentStore.OpenFile(item.Path);
    }
}
