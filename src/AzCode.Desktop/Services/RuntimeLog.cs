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

    /// <summary>读取当天日志尾部（最多 <paramref name="lines"/> 行）。</summary>
    public static string Tail(int lines = 300)
    {
        try
        {
            if (!File.Exists(TodayPath)) return "（今天还没有日志）";
            var all = File.ReadAllLines(TodayPath);
            var tail = all.Length <= lines ? all : all[^lines..];
            return string.Join(Environment.NewLine, tail);
        }
        catch (Exception ex)
        {
            return $"读取日志失败：{ex.Message}";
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
