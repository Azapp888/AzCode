using System.Reflection;
using System.Text.Json.Nodes;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services;

/// <summary>工具执行上下文：模块共享的运行时状态。</summary>
public sealed class ToolContext
{
    public required AppConfig Config { get; init; }

    public required SkillStore Skills { get; init; }
}

/// <summary>
/// 工具模块扩展缝：在 Services/Tools/ 下新建实现类即可注册新工具，AgentRunner 不改。
/// 实现类需有公共无参构造函数。
/// </summary>
public interface IAgentToolModule
{
    /// <summary>本模块的工具定义（OpenAI function 格式），声明顺序即请求内顺序。</summary>
    IReadOnlyList<JsonObject> Tools { get; }

    /// <summary>执行本模块的工具；name 一定取自 <see cref="Tools"/>。</summary>
    Task<string> ExecuteAsync(string name, JsonObject args, ToolContext ctx, CancellationToken ct);
}

/// <summary>
/// 反射发现同程序集内的 <see cref="IAgentToolModule"/> 并组装工具列表。
/// 顺序规则：先按类型全名 ordinal 排序，再按模块内声明顺序 —— 进程重启后字节一致，
/// 提示词前缀缓存不会因顺序漂移而失效。
/// </summary>
public static class ToolRegistry
{
    public static IReadOnlyList<IAgentToolModule> Modules { get; } = Discover();

    private static JsonArray? _tools;
    private static Dictionary<string, IAgentToolModule>? _byName;

    /// <summary>组装给模型的 tools 数组；单例复用，保持顺序与内容稳定。</summary>
    public static JsonArray BuildTools()
    {
        if (_tools is not null) return _tools;

        var arr = new JsonArray();
        foreach (var module in Modules)
            foreach (var tool in module.Tools)
                arr.Add(tool);
        return _tools = arr;
    }

    public static IAgentToolModule? Find(string name)
    {
        if (_byName is null)
        {
            var map = new Dictionary<string, IAgentToolModule>(StringComparer.Ordinal);
            foreach (var module in Modules)
                foreach (var tool in module.Tools)
                {
                    var toolName = tool["function"]?["name"]?.ToString();
                    if (!string.IsNullOrEmpty(toolName) && !map.ContainsKey(toolName))
                        map[toolName] = module;
                }
            _byName = map;
        }
        return _byName.TryGetValue(name, out var found) ? found : null;
    }

    private static List<IAgentToolModule> Discover()
    {
        var assembly = typeof(ToolRegistry).Assembly;
        var modules = new List<IAgentToolModule>();
        foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition) continue;
            if (!typeof(IAgentToolModule).IsAssignableFrom(type)) continue;
            if (type.GetConstructor(Type.EmptyTypes) is null) continue;
            if (Activator.CreateInstance(type) is IAgentToolModule module) modules.Add(module);
        }
        return modules;
    }
}

/// <summary>工具返回值与参数的 JSON 小工具。</summary>
public static class ToolJson
{
    public static string Ok() => """{"ok":true}""";

    public static string Fail(string message) =>
        new JsonObject { ["ok"] = false, ["error"] = message }.ToJsonString();

    public static JsonObject ParseArgs(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new JsonObject();
        try
        {
            return JsonNode.Parse(raw) as JsonObject ?? new JsonObject();
        }
        catch
        {
            return new JsonObject();
        }
    }
}
