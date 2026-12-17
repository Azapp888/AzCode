using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Text.Json;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>
/// 连接测试与模型列表拉取（设置 → 模型 用）。
/// 先试 /models；网关不支持时退化成一次最小 chat 请求，两种都失败才报错。
/// </summary>
public static class LlmProbe
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>拉取该账号可用的模型 id 列表；失败抛 <see cref="LlmException"/>。</summary>
    public static async Task<List<string>> ListModelsAsync(ProviderAccount provider, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
            throw new LlmException(401, "请先填写 API Key。");

        using var req = new HttpRequestMessage(HttpMethod.Get, ListUrl(provider));
        ApplyAuth(req, provider);

        using var resp = await Http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new LlmException((int)resp.StatusCode, LlmErrors.Describe((int)resp.StatusCode, body));

        var list = new List<string>();
        try
        {
            var node = JsonNode.Parse(body);
            var array = provider.Kind switch
            {
                ProviderKind.Gemini => node?["models"] as JsonArray,
                _ => node?["data"] as JsonArray,
            };
            foreach (var item in array ?? new JsonArray())
            {
                var id = item?["id"]?.ToString() ?? item?["name"]?.ToString() ?? item?["model"]?.ToString();
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (id.StartsWith("models/", StringComparison.OrdinalIgnoreCase)) id = id[7..];
                list.Add(id!);
            }
        }
        catch (JsonException)
        {
            // 非 JSON 列表响应：交给上层显示原文
        }

        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    /// <summary>测试连接：能列出模型或能完成一次最小对话都算成功。</summary>
    public static async Task<string> TestAsync(AppConfig cfg, ProviderAccount provider, CancellationToken ct)
    {
        try
        {
            var models = await ListModelsAsync(provider, ct);
            if (models.Count > 0)
                return $"连接成功，可用模型 {models.Count} 个，例如：{models[0]}";
        }
        catch (LlmException ex) when (ex.StatusCode is not 401 and not 403)
        {
            // /models 不可用（部分网关不实现）：继续尝试一次最小对话
        }

        var probe = new AppConfig { Model = provider.Model, Temperature = 0.2 };
        probe.Providers.Add(provider.Clone());
        probe.ActiveProviderId = provider.Id;

        var reply = await new Services.LlmRouter().ChatAsync(
            probe,
            new List<Models.ChatMessage> { new() { Role = "user", Content = "回复“ok”两个字即可。" } },
            new JsonArray(),
            null,
            ct);

        var text = (reply.Content ?? "").Trim();
        return text.Length > 0
            ? $"连接成功，模型回复：{(text.Length > 60 ? text[..60] + "…" : text)}"
            : "连接成功（模型返回空文本）";
    }

    private static string ListUrl(ProviderAccount provider)
    {
        var baseUrl = string.IsNullOrWhiteSpace(provider.BaseUrl) ? "" : provider.BaseUrl.TrimEnd('/');
        if (baseUrl.EndsWith("/models", StringComparison.OrdinalIgnoreCase)) return baseUrl;
        return provider.Kind switch
        {
            ProviderKind.Anthropic => baseUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                ? $"{baseUrl}/models"
                : $"{baseUrl}/v1/models",
            ProviderKind.Gemini => $"{baseUrl}/v1beta/models?key={Uri.EscapeDataString(provider.ApiKey)}",
            _ => $"{baseUrl}/models",
        };
    }

    private static void ApplyAuth(HttpRequestMessage req, ProviderAccount provider)
    {
        if (provider.Kind == ProviderKind.Anthropic)
        {
            req.Headers.Add("x-api-key", provider.ApiKey);
            req.Headers.Add("anthropic-version", "2023-06-01");
        }
        else if (provider.Kind == ProviderKind.OpenAi)
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey);
        }
    }
}
