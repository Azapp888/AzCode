using System.Net.Http;
using System.Text.Json.Nodes;
using AzCode.Desktop.Models;

namespace AzCode.Desktop.Services.Llm;

/// <summary>模型层异常：带 HTTP 状态码，便于上层给出中文提示与「去参重试」判断。</summary>
public sealed class LlmException : Exception
{
    public LlmException(int statusCode, string message) : base(message) => StatusCode = statusCode;

    public int StatusCode { get; }
}

public static class LlmErrors
{
    /// <summary>把网关的英文/JSON 错误转成中文可读提示。</summary>
    public static string Describe(int status, string body) => status switch
    {
        400 or 422 => $"请求参数被模型服务拒绝（{status}）：{Snip(body)}",
        401 or 403 => $"密钥无效或没有权限（{status}），请检查「设置 → 模型」里的 API Key。",
        404 => $"接口地址或模型名不正确（404）：{Snip(body)}",
        413 => $"请求体过大（413），请减少附件或历史长度。",
        429 => $"触发限流或额度不足（429）：{Snip(body)}",
        >= 500 => $"模型服务暂时不可用（{status}）：{Snip(body)}",
        _ => $"模型服务返回 {status}：{Snip(body)}",
    };

    /// <summary>截取响应体里最有用的一段（兼容 {"error":{"message":...}} 与纯文本）。</summary>
    public static string Snip(string body)
    {
        var text = (body ?? "").Trim();
        if (text.Length == 0) return "（空响应）";
        try
        {
            if (JsonNode.Parse(text) is JsonObject obj)
            {
                var message = obj["error"] is JsonObject eo
                    ? eo["message"]?.ToString()
                    : obj["error"]?.ToString() ?? obj["message"]?.ToString();
                if (!string.IsNullOrWhiteSpace(message)) text = message!;
            }
        }
        catch
        {
            // 非 JSON 响应体按原文处理
        }

        return text.Length <= 300 ? text : text[..300] + "…";
    }

    /// <summary>把传输层异常也翻成中文，界面上直接可读。</summary>
    public static string Friendly(Exception ex) => ex switch
    {
        LlmException => ex.Message,
        HttpRequestException => "无法连接模型服务：请检查 Base URL、网络或代理设置。",
        TaskCanceledException => "请求模型服务超时：可稍后重试，或把思考深度调低。",
        _ => ex.Message,
    };
}

/// <summary>
/// 流式容错：SSE 失败且尚未吐出任何增量时，回退一次非流式请求。
/// 已经出现增量的情况不复用，避免正文重复半截。
/// </summary>
public static class LlmFallback
{
    public static async Task<ChatMessage> StreamOrOnceAsync(
        Action<string>? onDelta,
        Func<Action<string>?, Task<ChatMessage>> run,
        CancellationToken ct)
    {
        try
        {
            if (onDelta is null) return await run(null);

            var emitted = false;
            try
            {
                return await run(delta =>
                {
                    emitted = true;
                    onDelta(delta);
                });
            }
            catch (Exception ex) when (!emitted && IsRecoverable(ex, ct))
            {
                // ponytail: 只认「流式不被支持」这类失败；鉴权/限流错误重试无意义，直接抛。
                return await run(null);
            }
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException(0, LlmErrors.Friendly(ex));
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new LlmException(0, LlmErrors.Friendly(ex));
        }
    }

    private static bool IsRecoverable(Exception ex, CancellationToken ct) => ex switch
    {
        OperationCanceledException => false,
        LlmException { StatusCode: 401 or 403 or 429 } => false,
        // 400/422 说明请求体本身被拒（参数方言/多模态），重发同样内容无意义；
        // 只有明确抱怨 stream 时才值得按非流式再试一次。
        LlmException { StatusCode: 400 or 422 } e => e.Message.Contains("stream", StringComparison.OrdinalIgnoreCase),
        _ => !ct.IsCancellationRequested,
    };
}

/// <summary>data: URL 拆解（附件域把图片/音频编码成 data URL，各家协议要 base64 + mime）。</summary>
public static class DataUrl
{
    public static bool TryParse(string? url, out string mime, out string data)
    {
        mime = "application/octet-stream";
        data = "";
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return false;

        var comma = url.IndexOf(',');
        if (comma < 0) return false;

        var header = url[5..comma]; // e.g. image/png;base64
        var isBase64 = header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
        mime = isBase64 ? header[..^7] : header;
        data = isBase64 ? url[(comma + 1)..] : Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(url[(comma + 1)..]));
        return mime.Length > 0 && data.Length > 0;
    }
}
