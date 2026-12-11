using System.Windows;
using System.Windows.Controls;

namespace AzCode.Desktop.Controls;

/// <summary>输入区附件条占位控件；附件域接管后在这里放缩略图胶囊与文件类型图标。</summary>
public partial class AttachmentBar : UserControl
{
    /// <summary>点击附件入口。附件域会改成打开文件选择器。</summary>
    public event Action? AttachClicked;

    public AttachmentBar() => InitializeComponent();

    /// <summary>附件数量提示（占位阶段只显示文案）。</summary>
    public void SetHint(string? hint) =>
        TxtHint.Text = string.IsNullOrWhiteSpace(hint) ? "附件即将上线" : hint!;

    private void BtnAttach_Click(object sender, RoutedEventArgs e) => AttachClicked?.Invoke();
}
