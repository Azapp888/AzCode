using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;

namespace AzCode.Desktop.Services.Llm;

/// <summary>SSE 逐行读取：三家协议的流式响应都是 text/event-stream 的 data: 行。</summary>
public static class SseReader
{
    public static async IAsyncEnumerable<string> LinesAsync(
        HttpResponseMessage response,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null) yield break;
            yield return line;
        }
    }

    /// <summary>取 data: 后面的内容；非 data 行返回空串。</summary>
    public static string Payload(string line)
    {
        const string prefix = "data:";
        if (!line.StartsWith(prefix, StringComparison.Ordinal)) return "";
        return line[prefix.Length..].Trim();
    }
}
