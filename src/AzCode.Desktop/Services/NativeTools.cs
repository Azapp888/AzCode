using System.Text.Json.Nodes;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services;

/// <summary>
/// 原生桌面能力工具模块（native 域）：滚动/拖拽/启动应用/窗口枚举与聚焦/剪贴板/截图/等待。
/// 由 ToolRegistry 反射注册，声明顺序固定，不破坏提示词前缀缓存。
/// </summary>
public sealed class NativeTools : IAgentToolModule
{
    private static readonly IReadOnlyList<JsonObject> Definitions = Build();

    public IReadOnlyList<JsonObject> Tools => Definitions;

    public Task<string> ExecuteAsync(string name, JsonObject args, ToolContext ctx, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Run(name, args));
    }

    private static string Run(string name, JsonObject args)
    {
        switch (name)
        {
            case "scroll":
                return WindowsAutomation.ScrollAt(Int(args, "x"), Int(args, "y"), Int(args, "notches", 3));

            case "drag":
                return WindowsAutomation.DragTo(
                    Int(args, "x1"), Int(args, "y1"), Int(args, "x2"), Int(args, "y2"), Int(args, "steps", 14));

            case "launch_app":
            {
                var target = args["target"]?.ToString()?.Trim() ?? "";
                if (target.Length == 0) return ToolJson.Fail("缺少 target");
                return WindowsAutomation.LaunchApp(
                    target,
                    args["args"]?.ToString(),
                    args["workdir"]?.ToString(),
                    Int(args, "wait_ms", 1500));
            }

            case "list_windows":
                return WindowsAutomation.ListWindows(Int(args, "limit", 40));

            case "focus_window":
            {
                var handle = args["handle"] is null ? (long?)null : (long)args["handle"]!.GetValue<double>();
                var maximize = args["maximize"] is not null && args["maximize"]!.GetValue<bool>();
                return WindowsAutomation.FocusWindow(handle, args["title"]?.ToString(), maximize);
            }

            case "clipboard_get":
                return WindowsAutomation.ClipboardText();

            case "clipboard_set":
            {
                var text = args["text"]?.ToString() ?? "";
                return WindowsAutomation.SetClipboardText(text);
            }

            case "screenshot":
            {
                var handle = args["handle"] is null ? (long?)null : (long)args["handle"]!.GetValue<double>();
                return WindowsAutomation.Screenshot(args["path"]?.ToString(), handle, args["title"]?.ToString());
            }

            case "wait":
                return WindowsAutomation.Wait(Int(args, "ms", 800));

            default:
                return ToolJson.Fail($"未知工具 {name}");
        }
    }

    private static int Int(JsonObject args, string key, int fallback = 0)
    {
        try
        {
            return args[key] is { } node ? (int)node.GetValue<double>() : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static IReadOnlyList<JsonObject> Build()
    {
        JsonObject Fn(string name, string desc, JsonObject props, string[] required) => new()
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = name,
                ["description"] = desc,
                ["parameters"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = props,
                    ["required"] = new JsonArray(required.Select(r => JsonValue.Create(r)!).ToArray()),
                },
            },
        };

        JsonObject Num(string desc) => new() { ["type"] = "number", ["description"] = desc };
        JsonObject Str(string desc) => new() { ["type"] = "string", ["description"] = desc };
        JsonObject Bool(string desc) => new() { ["type"] = "boolean", ["description"] = desc };

        return new List<JsonObject>
        {
            Fn("scroll", "在窗口坐标处滚动鼠标滚轮。", new JsonObject
            {
                ["x"] = Num("X 屏幕坐标，省略则在当前位置滚动"),
                ["y"] = Num("Y 屏幕坐标"),
                ["notches"] = Num("滚动格数，正数向下、负数向上，默认 3"),
            }, Array.Empty<string>()),

            Fn("drag", "按住左键从起点拖到终点（拖动滑块、选中文本、移动文件）。", new JsonObject
            {
                ["x1"] = Num("起点 X"),
                ["y1"] = Num("起点 Y"),
                ["x2"] = Num("终点 X"),
                ["y2"] = Num("终点 Y"),
                ["steps"] = Num("中间移动步数，默认 14"),
            }, new[] { "x1", "y1", "x2", "y2" }),

            Fn("launch_app", "启动程序或打开文件/文件夹，可等待主窗口出现。", new JsonObject
            {
                ["target"] = Str("可执行文件、文档路径或命令（如 notepad.exe）"),
                ["args"] = Str("命令行参数"),
                ["workdir"] = Str("工作目录"),
                ["wait_ms"] = Num("等待主窗口出现的毫秒数，默认 1500"),
            }, new[] { "target" }),

            Fn("list_windows", "列出当前可见的顶层窗口（句柄、标题、进程、是否最小化）。", new JsonObject
            {
                ["limit"] = Num("最多返回条数，默认 40"),
            }, Array.Empty<string>()),

            Fn("focus_window", "把窗口带到前台，可顺便最大化。handle 与 title 二选一。", new JsonObject
            {
                ["handle"] = Num("窗口句柄（来自 list_windows）"),
                ["title"] = Str("窗口标题片段"),
                ["maximize"] = Bool("是否最大化"),
            }, Array.Empty<string>()),

            Fn("clipboard_get", "读取剪贴板文本。", new JsonObject(), Array.Empty<string>()),

            Fn("clipboard_set", "把文本写入剪贴板。", new JsonObject
            {
                ["text"] = Str("要写入的文本"),
            }, new[] { "text" }),

            Fn("screenshot", "截图并保存为 PNG，返回文件路径与尺寸。省略 handle/title 时截整个屏幕。", new JsonObject
            {
                ["path"] = Str("保存路径，省略则写入 %APPDATA%\\AzCode\\shots"),
                ["handle"] = Num("只截某个窗口：窗口句柄（来自 list_windows）"),
                ["title"] = Str("只截某个窗口：窗口标题片段"),
            }, Array.Empty<string>()),

            Fn("wait", "等待若干毫秒（上限 10000），用于等界面加载。", new JsonObject
            {
                ["ms"] = Num("等待毫秒数"),
            }, new[] { "ms" }),
        };
    }
}
