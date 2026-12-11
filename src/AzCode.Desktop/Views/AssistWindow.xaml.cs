using System.Windows;
using System.Windows.Input;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Views;

/// <summary>
/// 悬浮助理：全局热键唤出的无边框置顶小窗，输入任务直接交给 AgentRunner 执行，
/// 显示流式输出与工具状态，Esc 收起，可拖动。复用主窗口的配置与工具集。
/// </summary>
public partial class AssistWindow : Window
{
    private AgentRunner? _runner;
    private CancellationTokenSource? _cts;

    public AssistWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => TxtTask.Focus();
    }

    /// <summary>显示在屏幕下方居中并聚焦输入框。</summary>
    public void ShowForInput()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + area.Height - Height - 40;

        Show();
        Activate();
        TxtTask.Focus();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        Hide();
        e.Handled = true;
    }

    private void Root_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch { /* 拖动期间窗口可能已关闭 */ }
    }

    private void BtnHide_Click(object sender, RoutedEventArgs e) => Hide();

    /// <summary>回主窗：收起小窗并激活主窗口（小窗不持有任何主窗状态，只做激活）。</summary>
    private void BtnMain_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        if (Application.Current?.MainWindow is not { } main) return;
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Show();
        main.Activate();
    }

    private void TxtTask_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers == ModifierKeys.Shift) return;
        e.Handled = true;
        _ = RunAsync();
    }

    private void BtnRun_Click(object sender, RoutedEventArgs e) => _ = RunAsync();

    private async Task RunAsync()
    {
        if (_runner is not null) return;

        var task = TxtTask.Text.Trim();
        if (task.Length == 0) return;

        TxtTask.Clear();
        TxtOutput.Text = "";
        BtnRun.IsEnabled = false;

        if (!App.Config.HasApiKey)
        {
            TxtStatus.Text = "未配置模型 API Key，请先在主窗口「设置 → 模型」填写。";
            BtnRun.IsEnabled = true;
            return;
        }

        TxtStatus.Text = "正在执行…";
        RuntimeLog.Info($"悬浮助理任务：{task}");

        _cts = new CancellationTokenSource();
        _runner = new AgentRunner(App.Config);
        _runner.UiEvent += OnEvent;

        try
        {
            await _runner.RunAsync(task, _cts.Token);
            TxtStatus.Text = "完成";
        }
        catch (OperationCanceledException)
        {
            TxtStatus.Text = "已停止";
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "失败：" + ex.Message;
            RuntimeLog.Error("AssistWindow.RunAsync", ex);
        }
        finally
        {
            if (_runner is not null) _runner.UiEvent -= OnEvent;
            _runner = null;
            _cts?.Dispose();
            _cts = null;
            BtnRun.IsEnabled = true;
        }
    }

    private void OnEvent(AgentUiEvent ev) => Dispatcher.Invoke(() =>
    {
        switch (ev.Kind)
        {
            case AgentUiKind.Typing:
                TxtStatus.Text = "正在思考…";
                break;

            case AgentUiKind.AssistantDelta:
                TxtOutput.Text += ev.Text;
                ScrollOut.ScrollToEnd();
                break;

            case AgentUiKind.Assistant:
                TxtOutput.Text = ev.Text;
                ScrollOut.ScrollToEnd();
                break;

            case AgentUiKind.ToolStart:
                TxtStatus.Text = $"调用 {ev.Tool}…";
                break;

            case AgentUiKind.System:
            case AgentUiKind.Error:
                TxtStatus.Text = ev.Text;
                break;
        }
    });
}
