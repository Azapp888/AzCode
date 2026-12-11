using System.Windows.Controls;

namespace AzCode.Desktop.Pages;

/// <summary>设置 → 日志：热键/路径说明 + 内嵌日志查看器。</summary>
public partial class LogsSettingsView : UserControl, ISettingsSection
{
    public LogsSettingsView() => InitializeComponent();

    public void Refresh() => Logs.Refresh();
}
