using System.Windows;
using System.Windows.Controls;

namespace AzCode.Desktop.Controls;

/// <summary>输入区的模型选择入口占位控件；点击时由宿主决定去向（当前跳设置页）。</summary>
public partial class ModelPicker : UserControl
{
    public event Action? Clicked;

    public ModelPicker() => InitializeComponent();

    public void SetModel(string? model) =>
        Txt.Text = string.IsNullOrWhiteSpace(model) ? "未配置模型" : model!;

    private void Btn_Click(object sender, RoutedEventArgs e)
    {
        Btn.IsChecked = false;
        Clicked?.Invoke();
    }
}
