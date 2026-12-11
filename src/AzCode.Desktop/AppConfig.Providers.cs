using System.Text.Json.Serialization;

namespace AzCode.Desktop.Models;

/// <summary>
/// 多模型配置（providers 域）：厂商账号列表 + 当前账号 + 思考深度。
/// 旧 config.json 只有 DeepSeek 三件套时，<see cref="EnsureProviders"/> 会合成一个 Legacy 账号，
/// 并把两边字段双向镜像，保证旧配置继续可用。
/// </summary>
public sealed partial class AppConfig
{
    public List<ProviderAccount> Providers { get; set; } = new();

    public string ActiveProviderId { get; set; } = "";

    public ThinkingLevel Thinking { get; set; } = ThinkingLevel.Standard;

    /// <summary>补齐账号列表并保证 ActiveProviderId 有效；幂等，可在 Load/Save 时反复调用。</summary>
    public void EnsureProviders()
    {
        if (Providers.Count == 0)
        {
            Providers.Add(new ProviderAccount
            {
                Id = "legacy",
                Name = "DeepSeek",
                Kind = ProviderKind.OpenAi,
                BaseUrl = DeepSeekBaseUrl,
                ApiKey = DeepSeekApiKey,
                Model = Model,
                Legacy = true,
            });
            ActiveProviderId = "legacy";
        }

        // 用户可能直接改 config.json 的旧字段：空值从旧字段兜底，非空值以账号为准。
        var legacy = Providers.FirstOrDefault(p => p.Legacy);
        if (legacy is not null)
        {
            if (legacy.ApiKey.Length == 0) legacy.ApiKey = DeepSeekApiKey;
            if (legacy.BaseUrl.Length == 0) legacy.BaseUrl = DeepSeekBaseUrl;
            if (legacy.Model.Length == 0) legacy.Model = Model;
        }

        if (ActiveProviderId.Length == 0 || Providers.All(p => p.Id != ActiveProviderId))
            ActiveProviderId = (Providers.FirstOrDefault(p => p.Enabled) ?? Providers[0]).Id;
    }

    /// <summary>当前账号是否已有可用密钥（旧版环境变量也算）。</summary>
    [JsonIgnore]
    public bool HasApiKey => ActiveProvider().ApiKey.Length > 0 || EffectiveApiKey.Length > 0;

    public ProviderAccount ActiveProvider()
    {
        EnsureProviders();
        return Providers.FirstOrDefault(p => p.Id == ActiveProviderId) ?? Providers[0];
    }

    /// <summary>把 Legacy 账号写回 DeepSeek 三件套；Save 前调用。</summary>
    public void SyncLegacyProviders()
    {
        var legacy = Providers.FirstOrDefault(p => p.Legacy);
        if (legacy is null) return;
        DeepSeekApiKey = legacy.ApiKey;
        if (legacy.BaseUrl.Length > 0) DeepSeekBaseUrl = legacy.BaseUrl;
        if (legacy.Model.Length > 0) Model = legacy.Model;
    }

    /// <summary>切换当前账号，并把它的默认模型同步为全局当前模型。</summary>
    public void SelectProvider(string id)
    {
        EnsureProviders();
        var provider = Providers.FirstOrDefault(p => p.Id == id);
        if (provider is null) return;
        ActiveProviderId = provider.Id;
        if (!string.IsNullOrWhiteSpace(provider.Model)) Model = provider.Model;
    }
}
