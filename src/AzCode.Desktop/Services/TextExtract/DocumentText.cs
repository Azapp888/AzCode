using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using UglyToad.PdfPig;

namespace AzCode.Desktop.Services.TextExtract;

/// <summary>
/// 文档正文抽取：docx/xlsx/pptx 用 ZipArchive + XDocument（Office Open XML 就是 zip + xml），
/// PDF 用 PdfPig，纯文本/代码直接读。不新增第三方依赖。
/// </summary>
public static class DocumentText
{
    /// <summary>单文件抽取上限，超出截断并标记。</summary>
    public const int MaxChars = 200_000;

    public static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".json", ".jsonl", ".xml", ".yml", ".yaml", ".ini", ".log", ".csv", ".tsv",
        ".cs", ".js", ".ts", ".tsx", ".jsx", ".py", ".java", ".kt", ".kts", ".go", ".rs", ".c", ".h", ".cpp",
        ".hpp", ".sh", ".ps1", ".bat", ".sql", ".html", ".css", ".scss", ".toml", ".gradle", ".cfg", ".conf",
    };

    /// <summary>按扩展名抽取正文；不支持的类型返回 null（error 给出中文原因）。</summary>
    public static string? Extract(string path, out bool truncated) => Extract(path, out truncated, out _);

    /// <summary>同上，额外回报解析失败原因，供界面提示「这个文件读不出正文」。</summary>
    public static string? Extract(string path, out bool truncated, out string? error)
    {
        truncated = false;
        error = null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            var text = ext switch
            {
                ".pdf" => FromPdf(path),
                ".docx" => FromDocx(path),
                ".xlsx" => FromXlsx(path),
                ".pptx" => FromPptx(path),
                _ when TextExtensions.Contains(ext) => File.ReadAllText(path),
                _ => null,
            };

            if (text is null) return null;
            if (text.Length > MaxChars)
            {
                truncated = true;
                return text[..MaxChars] + "\n…（内容过长，已截断）";
            }
            return text;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static string FromPdf(string path)
    {
        var sb = new StringBuilder();
        using var document = PdfDocument.Open(path);
        foreach (var page in document.GetPages())
        {
            sb.AppendLine(page.Text);
            if (sb.Length > MaxChars + 1024) break;
        }
        return sb.ToString();
    }

    private static string FromDocx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null) return "";

        using var stream = entry.Open();
        var doc = XDocument.Load(stream);
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        var sb = new StringBuilder();
        foreach (var paragraph in doc.Descendants(w + "p"))
        {
            var line = string.Concat(paragraph.Descendants(w + "t").Select(t => t.Value));
            if (line.Length > 0) sb.AppendLine(line);
        }
        return sb.ToString();
    }

    private static string FromXlsx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var sb = new StringBuilder();

        // 共享字符串表：单元格里存的是它的索引
        var shared = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is { } sharedEntry)
        {
            using var stream = sharedEntry.Open();
            var doc = XDocument.Load(stream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            shared.AddRange(doc.Descendants(ns + "si").Select(si => string.Concat(si.Descendants(ns + "t").Select(t => t.Value))));
        }

        var sheets = zip.Entries
            .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName, StringComparer.Ordinal)
            .Take(3);

        foreach (var sheet in sheets)
        {
            using var stream = sheet.Open();
            var doc = XDocument.Load(stream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

            sb.Append("## ").AppendLine(Path.GetFileNameWithoutExtension(sheet.FullName));
            foreach (var row in doc.Descendants(ns + "row"))
            {
                var cells = row.Descendants(ns + "c").Select(cell =>
                {
                    var value = cell.Element(ns + "v")?.Value ?? string.Empty;
                    var type = cell.Attribute("t")?.Value;

                    // 字符串单元格三种写法：sharedStrings 索引（Excel 默认）、
                    // 内联字符串 <is><t>（openpyxl/LibreOffice 常见）、公式结果 t="str"。
                    if (type == "s" && int.TryParse(value, out var index) && index >= 0 && index < shared.Count)
                        return shared[index];
                    if (type is "inlineStr" or "str" && cell.Descendants(ns + "t").Any())
                        return string.Concat(cell.Descendants(ns + "t").Select(t => t.Value));
                    return value;
                });
                var line = string.Join("\t", cells);
                if (line.Trim().Length > 0) sb.AppendLine(line);
            }
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string FromPptx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        var sb = new StringBuilder();

        var slides = zip.Entries
            .Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase)
                        && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName.Length)
            .ThenBy(e => e.FullName, StringComparer.Ordinal);

        var index = 0;
        foreach (var slide in slides)
        {
            using var stream = slide.Open();
            var doc = XDocument.Load(stream);
            sb.Append("## 第 ").Append(++index).AppendLine(" 页");
            foreach (var paragraph in doc.Descendants(a + "p"))
            {
                var line = string.Concat(paragraph.Descendants(a + "t").Select(t => t.Value));
                if (line.Length > 0) sb.AppendLine(line);
            }
        }

        return sb.ToString();
    }
}
