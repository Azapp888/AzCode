using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 运行日志页：展示当天日志尾部（打开/刷新即滚到最新），支持复制/清空/打开目录。
/// 大文件只读尾部 500KB，页脚注明「仅显示最近 N KB」。
/// </summary>
public partial class LogsPage : UserControl
{
    public LogsPage()
    {
        InitializeComponent();
        // 构造时先填一次内容，Loaded 后再滚到底 —— 布局没完成时 ScrollToEnd 是空操作。
        Refresh();
        Loaded += (_, _) => ScrollToBottom();
    }

    /// <summary>重新载入日志尾部，并滚到最新一行。</summary>
    public void Refresh()
    {
        var tail = RuntimeLog.ReadTail();
        TxtLog.Text = tail.Text;
        TxtPath.Text = Describe(tail);
        // 布局已完成时（点刷新、切回设置节）立刻到底；首屏再排一次延后的。
        TxtLog.ScrollToEnd();
        ScrollToBottom();
    }

    /// <summary>滚到底。用 BeginInvoke 排到布局之后再滚，否则 ExtentHeight 还是 0。</summary>
    private void ScrollToBottom() =>
        Dispatcher.BeginInvoke(new Action(() => TxtLog.ScrollToEnd()), DispatcherPriority.Loaded);

    /// <summary>页脚：路径 · 大小 · 行数；大文件标注只显示了尾部。</summary>
    private static string Describe(RuntimeLog.LogTail tail)
    {
        if (tail.Error is not null) return $"读取日志失败：{tail.Error}（{tail.Path}）";

        return tail.Truncated
            ? $"日志文件：{tail.Path} · 共 {Size(tail.FileBytes)} · 仅显示最近 {Size(tail.ShownBytes)}（{tail.ShownLines} 行）"
            : $"日志文件：{tail.Path} · {Size(tail.FileBytes)} · {tail.ShownLines} 行";
    }

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.#} MB",
    };

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => Refresh();

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(TxtLog.Text);
            RuntimeLog.Info("已复制日志到剪贴板");
            TxtPath.Text = Describe(RuntimeLog.ReadTail()) + " · 已复制";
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
