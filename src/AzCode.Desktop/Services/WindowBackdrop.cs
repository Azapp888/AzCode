using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AzCode.Desktop.Services;

/// <summary>
/// 原生窗口材质与标题栏：
///  - Win11 22H2+（build ≥ 22621）：DWMWA_SYSTEMBACKDROP_TYPE = 2（Mica）+ 圆角；
///  - Win11 21H2（22000+）：SetWindowCompositionAttribute 的 host backdrop（Mica 同通道）；
///  - Win10：Acrylic（ACCENT_ENABLE_ACRYLICBLURBEHIND），再不行就停在纯色窗口；
///  - 标题栏明暗：DWMWA_USE_IMMERSIVE_DARK_MODE（Win10 2004+ 用 20，1809+ 用 19）。
/// 做法参考 Windows 官方 Mica 文档与 WPF 社区通行实现（WpfMicaWindow，MIT）。
/// </summary>
public static class WindowBackdrop
{
    public enum BackdropKind
    {
        /// <summary>没有可用的系统材质，窗口用主题纯色。</summary>
        Solid,
        /// <summary>Win10 的亚克力模糊。</summary>
        Acrylic,
        /// <summary>Win11 的 Mica 云母材质。</summary>
        Mica,
    }

    private const int DwmwaUseImmersiveDarkMode = 20;   // Win10 2004 (build 18985) 起
    private const int DwmwaUseImmersiveDarkModeLegacy = 19; // Win10 1809
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;

    private const int WcaAccentPolicy = 19;
    private const int AccentEnableHostBackdrop = 5;
    private const int AccentEnableAcrylicBlurBehind = 4;

    public static BackdropKind Current { get; private set; } = BackdropKind.Solid;

    /// <summary>给已创建句柄的窗口套上材质，返回实际生效的种类。</summary>
    public static BackdropKind Apply(Window window, bool dark)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return Current;

        var build = Environment.OSVersion.Version.Build;
        var darkValue = dark ? 1 : 0;
        DwmSetWindowAttribute(
            hwnd, build >= 18985 ? DwmwaUseImmersiveDarkMode : DwmwaUseImmersiveDarkModeLegacy,
            ref darkValue, sizeof(int));

        BackdropKind kind;
        if (build >= 22621 && TrySystemBackdrop(hwnd))
        {
            kind = BackdropKind.Mica;
        }
        else if (build >= 22000 && TryComposition(hwnd, AccentEnableHostBackdrop, 0x00000000))
        {
            kind = BackdropKind.Mica;
        }
        else if (TryComposition(hwnd, AccentEnableAcrylicBlurBehind,
                     dark ? unchecked((int)0xCC171515) : unchecked((int)0xE0FCFBFA)))
        {
            kind = BackdropKind.Acrylic;
        }
        else
        {
            kind = BackdropKind.Solid;
        }

        if (build >= 22000)
        {
            var rounded = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref rounded, sizeof(int));
        }

        Current = kind;
        return kind;
    }

    private static bool TrySystemBackdrop(IntPtr hwnd)
    {
        var mica = 2; // DWMSBT_MAINWINDOW
        if (DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref mica, sizeof(int)) != 0) return false;

        // 让 DWM 把背板铺满整个客户区，否则只有标题栏是材质。
        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);
        return true;
    }

    private static bool TryComposition(IntPtr hwnd, int accentState, int gradientColor)
    {
        var policy = new AccentPolicy
        {
            AccentState = accentState,
            AccentFlags = 2, // 左右下三边
            GradientColor = gradientColor,
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                Data = ptr,
                SizeOfData = size,
            };
            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
}
