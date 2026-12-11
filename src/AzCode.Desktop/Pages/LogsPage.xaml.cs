using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>运行日志页：展示当天日志尾部，支持刷新/复制/清空/打开目录。</summary>
public partial class LogsPage : UserControl
{
    public LogsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        Refresh();
    }

    public void Refresh()
    {
        TxtLog.Text = RuntimeLog.Tail(400);
        TxtPath.Text = "日志文件：" + RuntimeLog.TodayPath;
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => Refresh();

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(TxtLog.Text);
            RuntimeLog.Info("已复制日志到剪贴板");
        }
        catch
        {
            // 剪贴板占用时忽略
        }
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        RuntimeLog.ClearToday();
        Refresh();
    }

    private void BtnOpen_Click(object sender, RoutedEventArgs e) => RuntimeLog.OpenFolder();
}
