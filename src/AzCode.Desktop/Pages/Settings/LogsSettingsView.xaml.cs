using System.Windows.Controls;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>设置 → 日志：热键/路径说明 + 内嵌日志查看器。</summary>
public partial class LogsSettingsView : UserControl, ISettingsSection
{
    public LogsSettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    public void Refresh()
    {
        TxtHotkey.Text = "热键状态：" + GlobalHotkey.Status;
        Logs.Refresh();
    }
}
