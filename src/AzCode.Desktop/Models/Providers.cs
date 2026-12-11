using System.Text.Json.Serialization;

namespace AzCode.Desktop.Models;

/// <summary>协议族：决定用哪个适配器翻译请求体。</summary>
public enum ProviderKind
{
    OpenAi,
    Anthropic,
    Gemini,
}

/// <summary>思考深度四档，按厂商翻译成各自的参数（见 Services/Llm/*Client.cs）。</summary>
public enum ThinkingLevel
{
    Off,
    Fast,
    Standard,
    Deep,
}

/// <summary>
/// 一个厂商账号（多账号可并存，各自保存 BaseUrl / Key / 模型）。
/// 密钥只写本机 %APPDATA%\AzCode\config.json。
/// </summary>
public sealed class ProviderAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    /// <summary>显示名，如「DeepSeek 个人号」。</summary>
    public string Name { get; set; } = "OpenAI 兼容";

    public ProviderKind Kind { get; set; } = ProviderKind.OpenAi;

    public string BaseUrl { get; set; } = "";

    public string ApiKey { get; set; } = "";

    /// <summary>该账号默认模型；切换账号时同步到 AppConfig.Model。</summary>
    public string Model { get; set; } = "";

    /// <summary>已知模型列表（手填或从 /models 拉取）。</summary>
    public List<string> Models { get; set; } = new();

    public bool Enabled { get; set; } = true;

    /// <summary>由旧版 DeepSeek 字段迁移而来；为 true 时与 DeepSeek* 字段双向镜像。</summary>
    public bool Legacy { get; set; }

    [JsonIgnore]
    public string KindLabel => Kind switch
    {
        ProviderKind.Anthropic => "Anthropic",
        ProviderKind.Gemini => "Gemini",
        _ => "OpenAI 兼容",
    };

    /// <summary>列表行副标题。</summary>
    [JsonIgnore]
    public string Summary =>
        $"{KindLabel} · {(string.IsNullOrWhiteSpace(Model) ? "未选模型" : Model)}" + (Enabled ? "" : " · 已停用");

    public ProviderAccount Clone() => new()
    {
        Id = Id,
        Name = Name,
        Kind = Kind,
        BaseUrl = BaseUrl,
        ApiKey = ApiKey,
        Model = Model,
        Models = new List<string>(Models),
        Enabled = Enabled,
        Legacy = Legacy,
    };
}

/// <summary>常见厂商预设，仅用于「新增账号」时填默认值。</summary>
public static class ProviderPresets
{
    public sealed record Preset(string Name, ProviderKind Kind, string BaseUrl, string Model, string Hint);

    public static readonly IReadOnlyList<Preset> All = new List<Preset>
    {
        new("DeepSeek", ProviderKind.OpenAi, "https://api.deepseek.com/v1", "deepseek-chat", "官方 OpenAI 兼容接口"),
        new("豆包 / 火山方舟", ProviderKind.OpenAi, "https://ark.cn-beijing.volces.com/api/v3", "doubao-seed-1-6-250615", "模型名填推理接入点或模型 id"),
        new("SiliconFlow", ProviderKind.OpenAi, "https://api.siliconflow.cn/v1", "deepseek-ai/DeepSeek-V3", "聚合网关，兼容 OpenAI"),
        new("Moonshot", ProviderKind.OpenAi, "https://api.moonshot.cn/v1", "moonshot-v1-8k", "兼容 OpenAI"),
        new("任意 OpenAI 兼容", ProviderKind.OpenAi, "http://127.0.0.1:1234/v1", "local-model", "vLLM / LM Studio / Ollama 等"),
        new("Anthropic", ProviderKind.Anthropic, "https://api.anthropic.com", "claude-sonnet-4-5", "messages 协议"),
        new("Google Gemini", ProviderKind.Gemini, "https://generativelanguage.googleapis.com", "gemini-2.5-flash", "generateContent 协议"),
    };

    public static ProviderAccount Create(Preset preset) => new()
    {
        Name = preset.Name,
        Kind = preset.Kind,
        BaseUrl = preset.BaseUrl,
        Model = preset.Model,
        Models = new List<string> { preset.Model },
    };
}
