using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Controls;

/// <summary>
/// 输入区模型选择器：点开是「账号 → 模型」两级菜单 + 思考深度快捷切换 + 管理入口。
/// 选择结果直接写入 AppConfig 并落盘，聊天页 chip 文案即时刷新。
/// </summary>
public partial class ModelPicker : UserControl
{
    /// <summary>用户选择「管理模型…」时触发，宿主跳设置页。</summary>
    public event Action? Clicked;

    /// <summary>模型切换后通知宿主刷新显示。</summary>
    public event Action<string>? ModelChanged;

    public ModelPicker() => InitializeComponent();

    public void SetModel(string? model) =>
        Txt.Text = string.IsNullOrWhiteSpace(model) ? "未配置模型" : model!;

    private void Btn_Click(object sender, RoutedEventArgs e)
    {
        Btn.IsChecked = false;

        var cfg = App.Config;
        cfg.EnsureProviders();
        var current = cfg.ActiveProvider();

        var menu = new ContextMenu();

        foreach (var provider in cfg.Providers.Where(p => p.Enabled))
        {
            var account = new MenuItem
            {
                Header = provider.Id == current.Id ? $"● {provider.Name}" : provider.Name,
            };

            var models = new List<string>(provider.Models);
            if (provider.Model.Length > 0 && !models.Contains(provider.Model)) models.Insert(0, provider.Model);
            if (models.Count == 0) models.Add(string.IsNullOrWhiteSpace(provider.Model) ? "（未填写模型）" : provider.Model);

            foreach (var model in models)
            {
                var item = new MenuItem
                {
                    Header = provider.Id == current.Id && model == cfg.Model ? $"✓ {model}" : model,
                    IsEnabled = model != "（未填写模型）",
                };
                var captured = model;
                var owner = provider;
                item.Click += (_, _) => Apply(owner, captured);
                account.Items.Add(item);
            }

            menu.Items.Add(account);
        }

        menu.Items.Add(new Separator());

        var thinking = new MenuItem { Header = $"思考深度 · {ThinkingLabel(cfg.Thinking)}" };
        foreach (var level in new[] { ThinkingLevel.Off, ThinkingLevel.Fast, ThinkingLevel.Standard, ThinkingLevel.Deep })
        {
            var item = new MenuItem
            {
                Header = cfg.Thinking == level ? $"✓ {ThinkingLabel(level)}" : ThinkingLabel(level),
            };
            var captured = level;
            item.Click += (_, _) =>
            {
                cfg.Thinking = captured;
                cfg.Save();
            };
            thinking.Items.Add(item);
        }
        menu.Items.Add(thinking);

        menu.Items.Add(new Separator());
        var manage = new MenuItem { Header = "管理模型…" };
        manage.Click += (_, _) => Clicked?.Invoke();
        menu.Items.Add(manage);

        menu.PlacementTarget = Btn;
        menu.IsOpen = true;
    }

    private void Apply(ProviderAccount provider, string model)
    {
        var cfg = App.Config;
        cfg.SelectProvider(provider.Id);
        provider.Model = model;
        cfg.Model = model;
        cfg.Save();

        SetModel(model);
        ModelChanged?.Invoke(model);
    }

    private static string ThinkingLabel(ThinkingLevel level) => level switch
    {
        ThinkingLevel.Off => "关闭",
        ThinkingLevel.Fast => "快速",
        ThinkingLevel.Deep => "深度",
        _ => "标准",
    };
}
