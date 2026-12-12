using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using DocList = System.Windows.Documents.List;
using DocBlock = System.Windows.Documents.Block;
using DocInline = System.Windows.Documents.Inline;

namespace AzCode.Desktop.Controls;

/// <summary>
/// 轻量 Markdown → FlowDocument 渲染（Markdig 解析，BSD-2-Clause）。
/// 覆盖标题、段落、有序/无序列表、引用、代码块、行内代码、粗体/斜体、链接。
/// 颜色与字体用资源引用，主题切换时已渲染的消息也会跟着变。
/// </summary>
public static class MarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().Build();

    private static FontFamily MonoFont =>
        Application.Current?.TryFindResource("Font.Mono") as FontFamily ?? new FontFamily("Consolas");

    public static FlowDocument ToDocument(string markdown)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontSize = 15,
            TextAlignment = TextAlignment.Left,
        };
        AddBlocks(doc.Blocks, Markdown.Parse(markdown ?? "", Pipeline));
        return doc;
    }

    private static void AddBlocks(BlockCollection target, ContainerBlock source)
    {
        foreach (var block in source)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    target.Add(Paragraph(heading.Inline, heading.Level switch
                    {
                        1 => 20,
                        2 => 18,
                        3 => 16,
                        _ => 15,
                    }, bold: true, top: 12, bottom: 4));
                    break;

                case ParagraphBlock paragraph:
                    target.Add(Paragraph(paragraph.Inline, 15, bold: false, top: 0, bottom: 6));
                    break;

                case ListBlock list:
                    target.Add(RenderList(list));
                    break;

                case FencedCodeBlock fenced:
                    target.Add(CodeBlock(CodeText(fenced)));
                    break;

                case CodeBlock code:
                    target.Add(CodeBlock(CodeText(code)));
                    break;

                case QuoteBlock quote:
                {
                    // 引用块 = 两列 Table：左 3px 引导条（用主题既有画刷做底色），右列放原 Blocks。
                    // FlowDocument 的 Block 没有边框属性，所以引导条只能靠「窄单元格上色」实现；
                    // 右侧单元格保留斜体与 Text.Secondary 前景，并让高度随内容撑开。
                    // 经 captain 授权，只改本分支。
                    var bar = new TableCell { Padding = new Thickness(0), ColumnSpan = 1 };
                    bar.SetResourceReference(TextElement.BackgroundProperty, "Text.Caption");

                    var body = new TableCell
                    {
                        Padding = new Thickness(10, 0, 0, 0),
                        FontStyle = FontStyles.Italic,
                    };
                    body.SetResourceReference(TextElement.ForegroundProperty, "Text.Secondary");
                    AddBlocks(body.Blocks, quote);

                    var row = new TableRow();
                    row.Cells.Add(bar);
                    row.Cells.Add(body);

                    var group = new TableRowGroup();
                    group.Rows.Add(row);

                    var table = new Table
                    {
                        CellSpacing = 0,
                        Margin = new Thickness(0, 2, 0, 6),
                    };
                    table.Columns.Add(new TableColumn { Width = new GridLength(3) });
                    table.Columns.Add(new TableColumn());
                    table.RowGroups.Add(group);
                    target.Add(table);
                    break;
                }

                case HtmlBlock html:
                    target.Add(new Paragraph(new Run(CodeText(html)))
                    {
                        Margin = new Thickness(0, 0, 0, 6),
                        FontSize = 13,
                    });
                    break;

                // ThematicBreakBlock 等装饰性块在气泡里意义不大，直接跳过。
            }
        }
    }

    private static Paragraph Paragraph(ContainerInline? inline, double fontSize, bool bold, double top, double bottom)
    {
        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, top, 0, bottom),
            FontSize = fontSize,
            LineHeight = fontSize * 1.45,
        };
        if (bold) paragraph.FontWeight = FontWeights.Bold;
        if (inline is not null) AddInlines(paragraph.Inlines, inline);
        return paragraph;
    }

    private static DocBlock RenderList(ListBlock list)
    {
        var rendered = new DocList
        {
            MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
            Margin = new Thickness(0, 0, 0, 6),
            Padding = new Thickness(22, 0, 0, 0),
        };
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out var start) && start > 1)
            rendered.StartIndex = start;

        foreach (var child in list)
        {
            var item = new ListItem();
            if (child is ContainerBlock container) AddBlocks(item.Blocks, container);
            rendered.ListItems.Add(item);
        }
        return rendered;
    }

    private static DocBlock CodeBlock(string text)
    {
        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, 4, 0, 8),
            Padding = new Thickness(10, 8, 10, 8),
            FontFamily = MonoFont,
            FontSize = 12,
            LineHeight = 17,
        };
        paragraph.SetResourceReference(DocBlock.BackgroundProperty, "Surface.Muted");

        var lines = text.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) paragraph.Inlines.Add(new LineBreak());
            paragraph.Inlines.Add(new Run(lines[i]));
        }
        return paragraph;
    }

    private static string CodeText(LeafBlock block)
    {
        var sb = new StringBuilder();
        var lines = block.Lines;
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(lines.Lines[i].Slice.ToString());
        }
        return sb.ToString();
    }

    private static void AddInlines(InlineCollection target, ContainerInline container)
    {
        foreach (var node in container)
        {
            switch (node)
            {
                case LiteralInline literal:
                    target.Add(new Run(literal.Content.ToString()));
                    break;

                case CodeInline code:
                {
                    var run = new Run(code.Content) { FontFamily = MonoFont, FontSize = 13 };
                    run.SetResourceReference(TextElement.BackgroundProperty, "Surface.Muted");
                    target.Add(run);
                    break;
                }

                case EmphasisInline emphasis:
                {
                    Span span = emphasis.DelimiterChar == '~'
                        ? new Span { TextDecorations = TextDecorations.Strikethrough }
                        : emphasis.DelimiterCount >= 2 ? new Bold() : new Italic();
                    AddInlines(span.Inlines, emphasis);
                    target.Add(span);
                    break;
                }

                case LinkInline link:
                {
                    var content = new Span();
                    AddInlines(content.Inlines, link);
                    if (content.Inlines.Count == 0) content.Inlines.Add(new Run(link.Url ?? ""));
                    target.Add(HyperlinkFor(link.Url, content));
                    break;
                }

                case AutolinkInline auto:
                    target.Add(HyperlinkFor(auto.Url, new Span(new Run(auto.Url))));
                    break;

                case LineBreakInline:
                    target.Add(new LineBreak());
                    break;

                case HtmlInline html:
                    target.Add(new Run(html.Tag));
                    break;

                case ContainerInline nested:
                    AddInlines(target, nested);
                    break;
            }
        }
    }

    private static DocInline HyperlinkFor(string? url, Span content)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeMailto))
        {
            return content;
        }

        var link = new Hyperlink(content) { NavigateUri = uri };
        link.SetResourceReference(TextElement.ForegroundProperty, "Brand.Primary");
        link.RequestNavigate += (_, e) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch
            {
                // 打不开浏览器时静默忽略，不打断对话
            }
            e.Handled = true;
        };
        return link;
    }
}
