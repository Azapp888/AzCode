using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>设置 → 记忆：总开关、条目统计、清空入口。</summary>
public partial class MemorySettingsView : UserControl, ISettingsSection
{
    public MemorySettingsView()
    {
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        var enabled = App.Config.MemoryEnabled;
        MemoryStore.Enabled = enabled;
        ChipMemory.IsChecked = enabled;
        ChipMemory.Content = enabled ? "开启" : "关闭";

        var count = MemoryStore.All().Count;
        TxtCount.Text = $"{count} 条记忆";
        TxtPath.Text = MemoryStore.Path;
    }

    private void ChipMemory_Click(object sender, RoutedEventArgs e)
    {
        var enabled = ChipMemory.IsChecked == true;
        App.Config.MemoryEnabled = enabled;
        App.Config.Save();
        MemoryStore.Enabled = enabled;
        Refresh();
    }

    private void OpenMemoryPage_Click(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this) as MainWindow)?.ShowPage("memory");

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        if (MemoryStore.All().Count == 0) return;

        var confirm = MessageBox.Show("清空全部记忆？不可恢复。", "AzCode",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.OK) return;

        MemoryStore.Clear();
        Refresh();
    }
}
