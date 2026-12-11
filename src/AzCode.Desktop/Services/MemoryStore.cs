using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AzCode.Desktop.Services;

/// <summary>记忆分类：与 Android 端一致的敏感信息 / 使用习惯 / 技能方法 / 个性化。</summary>
public enum MemoryCategory
{
    Sensitive,
    Habit,
    Method,
    Personal,
}

/// <summary>一条长期记忆。</summary>
public sealed class MemoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public MemoryCategory Category { get; set; }

    public string Text { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string CategoryLabel => MemoryStore.Label(Category);
}

public sealed class MemoryFile
{
    public List<MemoryEntry> Entries { get; set; } = new();
}

/// <summary>
/// 长期记忆存储（%APPDATA%\AzCode\memory.json）：四类记忆 CRUD + 渲染成运行时 system 上下文。
/// 注入走 PromptCache.Memory.cs 的钩子，内容不变时 PromptCache 不会重复追加，前缀缓存保持温热。
/// </summary>
public static class MemoryStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static List<MemoryEntry>? _entries;

    /// <summary>总开关，启动时与设置页都会同步。</summary>
    public static bool Enabled { get; set; } = true;

    public static string Path => System.IO.Path.Combine(Models.AppConfig.ConfigDir, "memory.json");

    public static string Label(MemoryCategory category) => category switch
    {
        MemoryCategory.Sensitive => "敏感信息",
        MemoryCategory.Habit => "使用习惯",
        MemoryCategory.Method => "技能方法",
        _ => "个性化",
    };

    public static List<MemoryEntry> All()
    {
        if (_entries is not null) return _entries;
        try
        {
            if (File.Exists(Path))
                _entries = JsonSerializer.Deserialize<MemoryFile>(File.ReadAllText(Path), Options)?.Entries;
        }
        catch
        {
            // 文件损坏按空记忆处理，不阻断启动
        }
        return _entries ??= new List<MemoryEntry>();
    }

    public static MemoryEntry Add(MemoryCategory category, string text)
    {
        var entry = new MemoryEntry { Category = category, Text = text.Trim() };
        All().Add(entry);
        Save();
        return entry;
    }

    public static void Update(string id, MemoryCategory category, string text)
    {
        var entry = All().FirstOrDefault(e => e.Id == id);
        if (entry is null) return;
        entry.Category = category;
        entry.Text = text.Trim();
        Save();
    }

    public static void Remove(string id)
    {
        var entry = All().FirstOrDefault(e => e.Id == id);
        if (entry is null) return;
        All().Remove(entry);
        Save();
    }

    public static void Clear()
    {
        All().Clear();
        Save();
    }

    /// <summary>渲染成注入用的运行时上下文；关闭或为空时返回空串。</summary>
    public static string RenderForPrompt()
    {
        if (!Enabled) return "";
        var entries = All();
        if (entries.Count == 0) return "";

        var sb = new StringBuilder("【长期记忆】以下是用户已保存的偏好与事实，回答时直接沿用，不要重复询问：");
        foreach (var group in entries.GroupBy(e => e.Category).OrderBy(g => g.Key))
        {
            sb.Append("\n### ").Append(Label(group.Key));
            foreach (var entry in group)
                sb.Append("\n- ").Append(entry.Text);
        }
        return sb.ToString();
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Models.AppConfig.ConfigDir);
            var temp = Path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new MemoryFile { Entries = All() }, Options));
            if (File.Exists(Path)) File.Replace(temp, Path, null);
            else File.Move(temp, Path);
        }
        catch
        {
            // 写失败时内存里的记忆仍在，不影响当前会话
        }
    }
}
