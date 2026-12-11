using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 设置页宿主：只在分节之间切换，各节内容由 ModelSettingsView / MemorySettingsView / LogsSettingsView 提供，
/// 后续域只改自己那一节的 View，不动本文件。
/// </summary>
public partial class SettingsPage : UserControl
{
    private readonly AppConfig _cfg;
    private readonly Dictionary<string, UserControl> _sections = new();
    private bool _ready;

    public SettingsPage(AppConfig cfg)
    {
        _cfg = cfg;
        InitializeComponent();
        _ready = true;
        Select("model");
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not FrameworkElement el) return;
        Select(el.Tag as string ?? "model");
    }

    private void Select(string tag)
    {
        if (!_sections.TryGetValue(tag, out var view))
        {
            view = tag switch
            {
                "memory" => new MemorySettingsView(),
                "logs" => new LogsSettingsView(),
                _ => new ModelSettingsView(_cfg),
            };
            _sections[tag] = view;
        }

        SectionHost.Content = view;
        if (view is ISettingsSection section) section.Refresh();
    }
}

/// <summary>分节视图可选实现：每次切回该节时刷新显示。</summary>
public interface ISettingsSection
{
    void Refresh();
}
