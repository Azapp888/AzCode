using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace AzCode.Desktop.Services;

/// <summary>
/// 全局热键（Ctrl+Alt+Space 唤出悬浮助理）。注册失败时返回原因，调用方负责中文提示。
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0x4A21;
    private const int WmHotkey = 0x0312;

    private HwndSource? _source;
    private IntPtr _handle;
    private bool _registered;

    /// <summary>最近一次注册结果（中文），设置页直接显示，注册失败也不会影响主窗口。</summary>
    public static string Status { get; private set; } = "尚未注册";

    public event Action? Pressed;

    /// <summary>在指定窗口上注册热键；失败返回 false（多半是被别的程序占用）。</summary>
    public bool Register(Window window, ModifierKeys modifiers, Key key)
    {
        try
        {
            _handle = new WindowInteropHelper(window).Handle;
            if (_handle == IntPtr.Zero)
            {
                Status = "注册失败：窗口句柄还没准备好";
                return false;
            }

            _source = HwndSource.FromHwnd(_handle);
            if (_source is null)
            {
                Status = "注册失败：拿不到窗口消息源";
                return false;
            }
            _source.AddHook(WndProc);

            var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            _registered = RegisterHotKey(_handle, HotkeyId, (uint)modifiers, vk);
            Status = _registered
                ? "Ctrl+Alt+Space 已注册"
                : "Ctrl+Alt+Space 注册失败（可能被其它程序占用）";
            return _registered;
        }
        catch (Exception ex)
        {
            Status = "注册失败：" + ex.Message;
            return false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        try
        {
            if (_registered && _handle != IntPtr.Zero) UnregisterHotKey(_handle, HotkeyId);
        }
        catch
        {
            // 窗口已销毁时忽略
        }

        _registered = false;
        _source?.RemoveHook(WndProc);
        _source = null;
        Status = "已释放（主窗口已关闭）";
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
