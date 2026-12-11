using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace AzCode.Desktop.Services;

/// <summary>
/// Windows 原生桌面能力（native 域）：滚动、拖拽、启动应用、窗口枚举/聚焦、
/// 剪贴板读写、截图、等待。P/Invoke 集中在本文件，工具注册在 Services/NativeTools.cs。
/// </summary>
public static partial class WindowsAutomation
{
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;

    // ==================== 滚动 ====================

    /// <summary>在指定坐标滚动鼠标滚轮（正数向下，负数向上）。</summary>
    public static string ScrollAt(int x, int y, int notches)
    {
        try
        {
            if (x > 0 || y > 0)
            {
                SetCursorPos(x, y);
                Thread.Sleep(25);
            }

            var clamped = Math.Clamp(notches, -20, 20);
            mouse_event(MOUSEEVENTF_WHEEL, 0, 0, unchecked((uint)(clamped * 120)), UIntPtr.Zero);
            return OkJson(new JsonObject { ["notches"] = clamped });
        }
        catch (Exception ex)
        {
            return FailJson(ex.Message);
        }
    }

    // ==================== 拖拽 ====================

    /// <summary>从起点按下拖动到终点后松开。</summary>
    public static string DragTo(int x1, int y1, int x2, int y2, int steps = 14)
    {
        try
        {
            steps = Math.Clamp(steps, 3, 60);
            SetCursorPos(x1, y1);
            Thread.Sleep(40);
            mouse_event(MOUSEEVENTF_LEFTDOWN, x1, y1, 0, UIntPtr.Zero);

            for (var i = 1; i <= steps; i++)
            {
                var x = x1 + (x2 - x1) * i / steps;
                var y = y1 + (y2 - y1) * i / steps;
                SetCursorPos(x, y);
                Thread.Sleep(12);
            }

            mouse_event(MOUSEEVENTF_LEFTUP, x2, y2, 0, UIntPtr.Zero);
            return OkJson(new JsonObject { ["from"] = $"{x1},{y1}", ["to"] = $"{x2},{y2}" });
        }
        catch (Exception ex)
        {
            return FailJson(ex.Message);
        }
    }

    // ==================== 启动应用 ====================

    /// <summary>启动程序/文档（走 shell 解析），可选等待主窗口出现。</summary>
    public static string LaunchApp(string target, string? arguments, string? workDir, int waitMs)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(target)) return FailJson("缺少 target");

            var psi = new ProcessStartInfo(target)
            {
                UseShellExecute = true,
                Arguments = arguments ?? "",
            };
            if (!string.IsNullOrWhiteSpace(workDir) && Directory.Exists(workDir))
                psi.WorkingDirectory = workDir;

            var process = Process.Start(psi);
            if (process is null) return FailJson("进程没有启动起来");

            waitMs = Math.Clamp(waitMs, 0, 20_000);
            var deadline = DateTime.Now.AddMilliseconds(waitMs);
            while (waitMs > 0 && DateTime.Now < deadline)
            {
                try
                {
                    process.Refresh();
                    if (process.MainWindowHandle != IntPtr.Zero) break;
                }
                catch
                {
                    break;
                }
                Thread.Sleep(150);
            }

            string? title = null;
            long hwnd = 0;
            try
            {
                if (process.MainWindowHandle != IntPtr.Zero)
                {
                    hwnd = process.MainWindowHandle.ToInt64();
                    title = process.MainWindowTitle;
                }
            }
            catch
            {
                // 某些进程不允许查询主窗口
            }

            return OkJson(new JsonObject
            {
                ["pid"] = SafePid(process),
                ["window_handle"] = hwnd,
                ["window"] = title ?? "",
            });
        }
        catch (Exception ex)
        {
            return FailJson(ex.Message);
        }
    }

    // ==================== 窗口 ====================

    /// <summary>枚举可见的顶层窗口。</summary>
    public static string ListWindows(int limit = 40)
    {
        try
        {
            var array = new JsonArray();
            EnumWindows((hwnd, _) =>
            {
                if (array.Count >= Math.Clamp(limit, 1, 200)) return false;
                if (!IsWindowVisible(hwnd)) return true;

                var length = GetWindowTextLength(hwnd);
                if (length <= 0) return true;

                var buffer = new System.Text.StringBuilder(length + 1);
                GetWindowText(hwnd, buffer, buffer.Capacity);
                var title = buffer.ToString();
                if (string.IsNullOrWhiteSpace(title)) return true;

                GetWindowThreadProcessId(hwnd, out var pid);
                array.Add(new JsonObject
                {
                    ["handle"] = hwnd.ToInt64(),
                    ["title"] = title,
                    ["pid"] = (int)pid,
                    ["minimized"] = IsIconic(hwnd),
                });
                return true;
            }, IntPtr.Zero);

            return OkJson(new JsonObject { ["count"] = array.Count, ["windows"] = array });
        }
        catch (Exception ex)
        {
            return FailJson(ex.Message);
        }
    }

    /// <summary>把某个窗口带到前台（可按 handle 或标题片段）。</summary>
    public static string FocusWindow(long? handle, string? title, bool maximize)
    {
        try
        {
            var hwnd = handle is > 0 ? new IntPtr(handle.Value) : FindWindowByTitle(title);
            if (hwnd == IntPtr.Zero) return FailJson("没有找到匹配的窗口");

            if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
            if (maximize) ShowWindow(hwnd, SwMaximize);
            var ok = SetForegroundWindow(hwnd);
            return OkJson(new JsonObject { ["handle"] = hwnd.ToInt64(), ["foreground"] = ok });
        }
        catch (Exception ex)
        {
            return FailJson(ex.Message);
        }
    }

    private static IntPtr FindWindowByTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return IntPtr.Zero;

        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            var length = GetWindowTextLength(hwnd);
            if (length <= 0) return true;

            var buffer = new System.Text.StringBuilder(length + 1);
            GetWindowText(hwnd, buffer, buffer.Capacity);
            if (!buffer.ToString().Contains(title, StringComparison.OrdinalIgnoreCase)) return true;

            found = hwnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    // ==================== 剪贴板 ====================

    /// <summary>读取剪贴板文本（STA 线程，1.5s 超时）。</summary>
    public static string ClipboardText()
    {
        string text = "";
        var thread = new Thread(() =>
        {
            try { text = System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : ""; }
            catch { /* 剪贴板被占用时返回空 */ }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join(1500);

        return OkJson(new JsonObject { ["text"] = text, ["length"] = text.Length });
    }

    /// <summary>写入剪贴板文本。</summary>
    public static string SetClipboardText(string text)
    {
        var ok = false;
        var thread = new Thread(() =>
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                ok = true;
            }
            catch
            {
                // 剪贴板被占用
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join(1500);

        return ok ? OkJson(new JsonObject { ["length"] = text.Length }) : FailJson("剪贴板被其它程序占用，写入失败");
    }

    // ==================== 截图 ====================

    /// <summary>
    /// 截图：不给 handle/title 就抓整个虚拟屏幕，给了就抓那个窗口；写成 PNG 并返回路径与尺寸。
    /// 走 GDI（本进程是 per-monitor DPI aware，拿到的是物理像素），不额外拉 System.Drawing。
    /// </summary>
    public static string Screenshot(string? path, long? handle = null, string? title = null)
    {
        try
        {
            var hwnd = IntPtr.Zero;
            if (handle is > 0) hwnd = new IntPtr(handle.Value);
            else if (!string.IsNullOrWhiteSpace(title)) hwnd = FindWindowByTitle(title);

            if (handle is > 0 && !IsWindow(hwnd)) return FailJson("目标窗口已关闭");
            if ((handle is null or <= 0) && !string.IsNullOrWhiteSpace(title) && hwnd == IntPtr.Zero)
                return FailJson($"没有找到标题包含「{title}」的窗口");

            int left = 0, top = 0, width, height;
            if (hwnd != IntPtr.Zero)
            {
                if (!GetWindowRect(hwnd, out var rect)) return FailJson("读取窗口尺寸失败");
                left = rect.Left;
                top = rect.Top;
                width = rect.Right - rect.Left;
                height = rect.Bottom - rect.Top;
            }
            else
            {
                left = GetSystemMetrics(SmXVirtualScreen);
                top = GetSystemMetrics(SmYVirtualScreen);
                width = GetSystemMetrics(SmCxVirtualScreen);
                height = GetSystemMetrics(SmCyVirtualScreen);
            }

            if (width <= 0 || height <= 0) return FailJson("目标区域为空，截不到内容");

            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AzCode", "shots");
            Directory.CreateDirectory(dir);
            var target = string.IsNullOrWhiteSpace(path)
                ? Path.Combine(dir, $"shot-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png")
                : path;
            var targetDir = Path.GetDirectoryName(Path.GetFullPath(target));
            if (!string.IsNullOrWhiteSpace(targetDir)) Directory.CreateDirectory(targetDir);

            var screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return FailJson("拿不到屏幕设备上下文");

            var memDc = CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero)
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                return FailJson("创建内存设备上下文失败");
            }

            var bitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (bitmap == IntPtr.Zero)
            {
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
                return FailJson($"创建位图失败（目标区域 {width}x{height}）");
            }

            var previous = SelectObject(memDc, bitmap);
            try
            {
                var copied = false;
                if (hwnd != IntPtr.Zero)
                    copied = PrintWindow(hwnd, memDc, PwRenderFullContent);

                if (!copied)
                {
                    var sourceDc = hwnd != IntPtr.Zero ? GetWindowDC(hwnd) : screenDc;
                    if (sourceDc != IntPtr.Zero)
                    {
                        copied = BitBlt(memDc, 0, 0, width, height, sourceDc,
                            hwnd != IntPtr.Zero ? 0 : left, hwnd != IntPtr.Zero ? 0 : top, SrcCopy);
                        if (hwnd != IntPtr.Zero) ReleaseDC(hwnd, sourceDc);
                    }
                }

                if (!copied) return FailJson("复制屏幕内容失败（可能被显卡驱动或受保护窗口拦截）");

                var frame = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    bitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                frame.Freeze();

                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
                using (var stream = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.Read))
                    encoder.Save(stream);

                return OkJson(new JsonObject
                {
                    ["path"] = target,
                    ["width"] = width,
                    ["height"] = height,
                    ["bytes"] = new FileInfo(target).Length,
                    ["window"] = hwnd != IntPtr.Zero ? SafeTitle(hwnd) : "",
                });
            }
            finally
            {
                SelectObject(memDc, previous);
                DeleteObject(bitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
        catch (Exception ex)
        {
            return FailJson(ex.Message);
        }
    }

    private static string SafeTitle(IntPtr hwnd)
    {
        try
        {
            var length = GetWindowTextLength(hwnd);
            if (length <= 0) return "";
            var buffer = new System.Text.StringBuilder(length + 1);
            GetWindowText(hwnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }
        catch
        {
            return "";
        }
    }

    // ==================== 等待 ====================

    /// <summary>等待若干毫秒（上限 10s，避免一次睡太久把任务卡死）。</summary>
    public static string Wait(int ms)
    {
        var clamped = Math.Clamp(ms, 0, 10_000);
        Thread.Sleep(clamped);
        return OkJson(new JsonObject { ["waited_ms"] = clamped });
    }

    // ==================== 内部 ====================

    private static long SafePid(Process process)
    {
        try { return process.Id; } catch { return 0; }
    }

    private static string OkJson(JsonObject body)
    {
        body["ok"] = true;
        return body.ToJsonString();
    }

    private static string FailJson(string message) =>
        new JsonObject { ["ok"] = false, ["error"] = message }.ToJsonString();

    private const int SwRestore = 9;
    private const int SwMaximize = 3;

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr destDc, int x, int y, int width, int height,
        IntPtr srcDc, int srcX, int srcY, uint rop);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private const uint SrcCopy = 0x00CC0020;
    private const uint PwRenderFullContent = 0x00000002;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
}
