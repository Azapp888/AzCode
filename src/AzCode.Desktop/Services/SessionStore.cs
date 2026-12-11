using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services;

/// <summary>会话索引项（不含消息本体，消息单独存 &lt;id&gt;.json）。</summary>
public sealed class SessionInfo
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = SessionStore.DefaultTitle;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string Subtitle => UpdatedAt.ToString("MM-dd HH:mm");
}

public sealed class SessionIndex
{
    public List<SessionInfo> Sessions { get; set; } = new();

    public string CurrentId { get; set; } = "";
}

/// <summary>
/// 多会话存储：%APPDATA%\AzCode\sessions\index.json 存索引，&lt;id&gt;.json 存单个会话的消息。
/// 旧版 conversation.json 首次启动自动迁移成一个会话（原文件保留为 .migrated 备份）。
/// 所有写入都用临时文件 + 替换，避免写坏。
/// </summary>
public static class SessionStore
{
    public const string DefaultTitle = "新对话";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static SessionIndex? _index;

    /// <summary>会话列表变化（新建/重命名/删除/切换）时触发，供侧栏刷新。</summary>
    public static event Action? Changed;

    public static string Dir => Path.Combine(AppConfig.ConfigDir, "sessions");

    private static string IndexPath => Path.Combine(Dir, "index.json");

    private static string LegacyPath => Path.Combine(AppConfig.ConfigDir, "conversation.json");

    public static IReadOnlyList<SessionInfo> List() =>
        Index().Sessions.OrderByDescending(s => s.UpdatedAt).ToList();

    public static string CurrentId => Index().CurrentId;

    public static SessionInfo? Current => Index().Sessions.FirstOrDefault(s => s.Id == CurrentId);

    public static SessionInfo New(string? title = null)
    {
        var index = Index();
        var info = new SessionInfo
        {
            Id = NewId(),
            Title = string.IsNullOrWhiteSpace(title) ? DefaultTitle : title.Trim(),
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
        };
        index.Sessions.Add(info);
        index.CurrentId = info.Id;
        SaveIndex();
        Changed?.Invoke();
        return info;
    }

    public static void Switch(string id)
    {
        var index = Index();
        if (index.Sessions.All(s => s.Id != id)) return;
        index.CurrentId = id;
        SaveIndex();
        Changed?.Invoke();
    }

    public static void Rename(string id, string title)
    {
        var info = Index().Sessions.FirstOrDefault(s => s.Id == id);
        if (info is null) return;
        var trimmed = title.Trim();
        if (trimmed.Length == 0) return;
        info.Title = trimmed.Length > 40 ? trimmed[..40] : trimmed;
        info.UpdatedAt = DateTime.Now;
        SaveIndex();
        Changed?.Invoke();
    }

    public static void Delete(string id)
    {
        var index = Index();
        var info = index.Sessions.FirstOrDefault(s => s.Id == id);
        if (info is null || index.Sessions.Count <= 1) return;

        index.Sessions.Remove(info);
        try { if (File.Exists(MessagesPath(id))) File.Delete(MessagesPath(id)); } catch { /* 忽略删除失败 */ }

        if (index.CurrentId == id)
            index.CurrentId = index.Sessions.OrderByDescending(s => s.UpdatedAt).First().Id;

        SaveIndex();
        Changed?.Invoke();
    }

    // ==================== 消息 ====================

    public static List<ChatMessage> LoadMessages(string id)
    {
        try
        {
            var path = MessagesPath(id);
            if (File.Exists(path))
                return JsonSerializer.Deserialize<List<ChatMessage>>(File.ReadAllText(path), Options) ?? new();
        }
        catch
        {
            // 会话文件损坏时按空历史处理
        }
        return new List<ChatMessage>();
    }

    public static void SaveMessages(string id, List<ChatMessage> messages)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            WriteAtomic(MessagesPath(id), JsonSerializer.Serialize(messages, Options));

            var info = Index().Sessions.FirstOrDefault(s => s.Id == id);
            if (info is null) return;

            info.UpdatedAt = DateTime.Now;
            if (info.Title == DefaultTitle)
            {
                var first = messages.FirstOrDefault(m => m.Role == "user" && !string.IsNullOrWhiteSpace(m.Content));
                if (first is not null) info.Title = AutoTitle(first.Content!);
            }
            SaveIndex();
            Changed?.Invoke();
        }
        catch
        {
            // 持久化失败不阻断任务
        }
    }

    public static void ClearCurrent() => SaveMessages(CurrentId, new List<ChatMessage>());

    // ==================== 内部 ====================

    private static string MessagesPath(string id) => Path.Combine(Dir, id + ".json");

    private static string NewId() =>
        DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..4];

    /// <summary>首条用户消息生成标题：去掉换行，取前 18 个字。</summary>
    private static string AutoTitle(string text)
    {
        var line = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return line.Length <= 18 ? line : line[..18] + "…";
    }

    private static SessionIndex Index()
    {
        if (_index is not null) return _index;

        try
        {
            if (File.Exists(IndexPath))
                _index = JsonSerializer.Deserialize<SessionIndex>(File.ReadAllText(IndexPath), Options);
        }
        catch
        {
            // 索引损坏：重建
        }

        _index ??= new SessionIndex();
        MigrateLegacy(_index);

        if (_index.Sessions.Count == 0)
            _index.Sessions.Add(new SessionInfo { Id = NewId(), Title = DefaultTitle, CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now });

        if (_index.CurrentId.Length == 0 || _index.Sessions.All(s => s.Id != _index.CurrentId))
            _index.CurrentId = _index.Sessions.OrderByDescending(s => s.UpdatedAt).First().Id;

        return _index;
    }

    /// <summary>旧单会话数据迁移：conversation.json → 一个会话，原文件改名为 .migrated 保留。</summary>
    private static void MigrateLegacy(SessionIndex index)
    {
        try
        {
            if (!File.Exists(LegacyPath)) return;

            var messages = JsonSerializer.Deserialize<List<ChatMessage>>(File.ReadAllText(LegacyPath), Options);
            if (messages is { Count: > 0 } && index.Sessions.Count == 0)
            {
                var info = new SessionInfo
                {
                    Id = NewId(),
                    Title = messages.FirstOrDefault(m => m.Role == "user") is { Content: { Length: > 0 } first }
                        ? AutoTitle(first)
                        : "迁移的会话",
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now,
                };
                Directory.CreateDirectory(Dir);
                WriteAtomic(MessagesPath(info.Id), JsonSerializer.Serialize(messages, Options));
                index.Sessions.Add(info);
                index.CurrentId = info.Id;
                SaveIndex();
            }

            File.Move(LegacyPath, LegacyPath + ".migrated", overwrite: true);
        }
        catch
        {
            // 迁移失败就保留原文件，下次再试
        }
    }

    private static void SaveIndex()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            WriteAtomic(IndexPath, JsonSerializer.Serialize(_index, Options));
        }
        catch
        {
            // 索引写失败时内存里的状态仍然可用
        }
    }

    /// <summary>临时文件 + 替换，避免半截文件。</summary>
    private static void WriteAtomic(string path, string content)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, content);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
