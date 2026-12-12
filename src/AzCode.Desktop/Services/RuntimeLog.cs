using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace AzCode.Desktop.Services;

/// <summary>
/// 运行日志：关键路径与未捕获异常按天落盘到 %APPDATA%\AzCode\logs。
/// 全局钩子在 App.OnStartup 里由 <see cref="Init"/> 装一次。
/// </summary>
public static class RuntimeLog
{
    private static readonly object Gate = new();
    private static bool _initialized;

    public static string Dir => Path.Combine(Models.AppConfig.ConfigDir, "logs");

    public static string TodayPath => Path.Combine(Dir, $"azcode-{DateTime.Now:yyyyMMdd}.log");

    public static void Init()
    {
        if (_initialized) return;
        _initialized = true;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Error("AppDomain.UnhandledException", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Error("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        };

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null)
            dispatcher.UnhandledException += (_, e) =>
            {
                Error("Dispatcher.UnhandledException", e.Exception);
                e.Handled = false; // 仍然让程序按原行为退出，只保证留下日志
            };

        Info("=== AzCode 启动 ===");
    }

    public static void Info(string message) => Write("INFO ", message);

    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string context, Exception? ex) =>
        Write("ERROR", ex is null ? context : $"{context}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");

    /// <summary>超过这个大小就只读尾部，避免把几十 MB 的日志一股脑塞进 TextBox。</summary>
    public const long InlineLimitBytes = 2 * 1024 * 1024;

    /// <summary>大文件时实际读取的尾部字节数。</summary>
    public const int TailWindowBytes = 500 * 1024;

    /// <summary>一次读取的结果：正文 + 给页脚用的文件信息。</summary>
    public sealed record LogTail(
        string Text,
        string Path,
        long FileBytes,
        int ShownBytes,
        int ShownLines,
        bool Truncated,
        string? Error = null);

    /// <summary>
    /// 读取日志尾部供界面显示。超过 <see cref="InlineLimitBytes"/> 时只取末尾
    /// <see cref="TailWindowBytes"/>，并丢掉开头被切断的半行（避免第一行是半截时间戳）。
    /// </summary>
    public static LogTail ReadTail(string? path = null, int maxBytes = TailWindowBytes)
    {
        var file = string.IsNullOrWhiteSpace(path) ? TodayPath : path;

        try
        {
            if (!File.Exists(file))
                return new LogTail("（今天还没有日志）", file, 0, 0, 0, false);

            var total = new FileInfo(file).Length;
            var truncated = total > InlineLimitBytes;
            var window = Math.Max(16 * 1024, maxBytes);
            var start = truncated ? Math.Max(0, total - window) : 0;

            // FileShare.ReadWrite：日志随时在追加，读的时候不能把写入端锁死。
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (start > 0) stream.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();

            if (start > 0)
            {
                var newline = text.IndexOf('\n');
                if (newline >= 0 && newline + 1 < text.Length) text = text[(newline + 1)..];
            }

            text = text.TrimEnd();
            var shownLines = text.Length == 0 ? 0 : text.Split('\n').Length;
            // ShownBytes 是真正读过的字节跨度（不是字符数），页脚直接拿它当「最近 N KB」。
            var shownBytes = (int)(total - start);
            return new LogTail(text, file, total, shownBytes, shownLines, truncated);
        }
        catch (Exception ex)
        {
            return new LogTail($"读取日志失败：{ex.Message}", file, 0, 0, 0, false, ex.Message);
        }
    }

    public static void ClearToday()
    {
        try
        {
            if (File.Exists(TodayPath)) File.Delete(TodayPath);
        }
        catch
        {
            // 日志清不掉不影响使用
        }
    }

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Dir) { UseShellExecute = true });
        }
        catch
        {
            // 打开资源管理器失败时忽略
        }
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {level} {message}{Environment.NewLine}";
                File.AppendAllText(TodayPath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // 写日志失败绝不能反过来影响主流程
        }
    }
}
