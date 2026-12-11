using System.Windows.Controls;

namespace AzCode.Desktop.Pages;

/// <summary>设置 → 记忆（占位）：记忆域接管后替换本视图。</summary>
public partial class MemorySettingsView : UserControl, ISettingsSection
{
    public MemorySettingsView() => InitializeComponent();

    public void Refresh()
    {
    }
}
