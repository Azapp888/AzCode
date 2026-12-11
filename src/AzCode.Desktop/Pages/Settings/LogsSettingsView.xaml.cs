using System.Windows.Controls;

namespace AzCode.Desktop.Pages;

/// <summary>设置 → 日志（占位）：日志域接管后替换本视图。</summary>
public partial class LogsSettingsView : UserControl, ISettingsSection
{
    public LogsSettingsView() => InitializeComponent();

    public void Refresh()
    {
    }
}
