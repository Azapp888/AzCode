using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AzCode.Desktop.Models;

/// <summary>
/// 多模态内容块：文本 / 图片 / 音频 / 文件。
/// 文本以外的块只做「模型层」描述，真正翻译成各家请求格式由 LLM 适配器负责
/// （当前 OpenAI 兼容实现按 OpenAI content parts 翻译）。
/// </summary>
public sealed class ContentPart
{
    public const string TextType = "text";
    public const string ImageType = "image";
    public const string AudioType = "audio";
    public const string FileType = "file";

    [JsonPropertyName("type")] public string Type { get; set; } = TextType;

    /// <summary>文本内容（type=text 时使用）。</summary>
    [JsonPropertyName("text")] public string? Text { get; set; }

    /// <summary>资源地址：data: URL、本地路径或远程 URL。</summary>
    [JsonPropertyName("url")] public string? Url { get; set; }

    /// <summary>MIME 类型，如 image/png、audio/wav。</summary>
    [JsonPropertyName("mimeType")] public string? MimeType { get; set; }

    /// <summary>文件名（type=file 时使用）。</summary>
    [JsonPropertyName("name")] public string? Name { get; set; }

    public static ContentPart FromText(string text) => new() { Type = TextType, Text = text };

    public bool IsText => Type == TextType;

    /// <summary>翻译成 OpenAI 兼容的 content part；未知类型退化为文本，避免请求体非法。</summary>
    public JsonObject ToWire()
    {
        switch (Type)
        {
            case ImageType:
                return new JsonObject
                {
                    ["type"] = "image_url",
                    ["image_url"] = new JsonObject { ["url"] = Url ?? "" },
                };
            case AudioType:
                return new JsonObject
                {
                    ["type"] = "input_audio",
                    ["input_audio"] = new JsonObject
                    {
                        ["data"] = Url ?? "",
                        ["format"] = MimeType ?? "wav",
                    },
                };
            case FileType:
                return new JsonObject
                {
                    ["type"] = "file",
                    ["file"] = new JsonObject
                    {
                        ["filename"] = Name ?? "file",
                        ["file_data"] = Url ?? "",
                    },
                };
            default:
                return new JsonObject { ["type"] = "text", ["text"] = Text ?? "" };
        }
    }
}
