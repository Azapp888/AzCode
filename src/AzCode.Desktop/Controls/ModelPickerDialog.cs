using System.Windows;
using System.Windows.Controls;

namespace AzCode.Desktop.Controls;

/// <summary>
/// 模型多选弹窗：把服务端拉回的模型列成勾选列表，已存在的条目默认不勾，
/// 用户可以全选/全不选，确认后返回所选项。纯代码构建，不依赖额外的 XAML 资源。
/// </summary>
public sealed class ModelPickerDialog : Window
{
    private readonly List<CheckBox> _boxes = new();

    /// <summary>用户确认后勾选的模型名（顺序与传入列表一致）。</summary>
    public List<string> Selected { get; } = new();

    private ModelPickerDialog(IReadOnlyList<string> models, IReadOnlyCollection<string> existing, string title)
    {
        Title = title;
        Width = 460;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanResize;
        SetResourceReference(BackgroundProperty, "Surface.Card");

        var root = new DockPanel { Margin = new Thickness(16) };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        var hint = new TextBlock
        {
            Text = $"服务端返回 {models.Count} 个模型，已添加的不再重复勾选。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Text.Caption");
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(hint);

        var selectAll = new Button
        {
            Content = "全选 / 全不选",
            Style = (Style)Application.Current.FindResource("Btn.Text"),
            MinWidth = 120,
        };
        selectAll.Click += (_, _) =>
        {
            var target = _boxes.Any(b => b.IsChecked != true);
            foreach (var box in _boxes) box.IsChecked = target;
        };
        buttons.Children.Add(selectAll);

        var ok = new Button
        {
            Content = "添加所选",
            Style = (Style)Application.Current.FindResource("Btn.Primary"),
            MinWidth = 110,
            Margin = new Thickness(8, 0, 0, 0),
        };
        ok.Click += (_, _) =>
        {
            Selected.Clear();
            for (var i = 0; i < _boxes.Count; i++)
                if (_boxes[i].IsChecked == true) Selected.Add(models[i]);
            DialogResult = true;
        };
        buttons.Children.Add(ok);

        var cancel = new Button
        {
            Content = "取消",
            Style = (Style)Application.Current.FindResource("Btn.Text"),
            MinWidth = 90,
            Margin = new Thickness(8, 0, 0, 0),
        };
        cancel.Click += (_, _) => DialogResult = false;
        buttons.Children.Add(cancel);

        var list = new StackPanel();
        foreach (var model in models)
        {
            var box = new CheckBox
            {
                Content = model,
                IsChecked = !existing.Contains(model),
                Margin = new Thickness(2, 6, 2, 6),
            };
            _boxes.Add(box);
            list.Children.Add(box);
        }

        root.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = list,
        });

        Content = root;
    }

    /// <summary>弹出选择框；用户取消时返回空列表。</summary>
    public static List<string> Show(
        Window? owner,
        IReadOnlyList<string> models,
        IReadOnlyCollection<string> existing,
        string title = "选择要添加的模型")
    {
        var dialog = new ModelPickerDialog(models, existing, title);
        if (owner is not null && owner.IsVisible)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true ? dialog.Selected : new List<string>();
    }
}
