using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Documents;
using AzCode.Desktop.Controls;

namespace AzCode.Desktop.Models;

/// <summary>界面上的一条消息，对应 Android 的 item_msg_* 布局类型。</summary>
public enum ChatKind
{
    Welcome,
    User,
    Assistant,
    System,
    Error,
    Tool,
    Typing,
}

/// <summary>AgentRunner 向界面推送的结构化事件。</summary>
public enum AgentUiKind
{
    Typing,
    AssistantDelta,
    Assistant,
    System,
    Error,
    ToolStart,
    ToolEnd,
}

public sealed record AgentUiEvent(AgentUiKind Kind, string Text, string? Tool = null);

/// <summary>消息气泡的数据项；工具卡支持展开/收起与状态文本变化。</summary>
public sealed class ChatItem : INotifyPropertyChanged
{
    public ChatKind Kind { get; init; }

    private string _text = "";

    /// <summary>正文；工具卡时表示调用参数。流式输出会持续改写，Document 随之失效重渲染。</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            _document = null;
            OnChanged();
            OnChanged(nameof(Document));
        }
    }

    public string? ToolName { get; init; }

    /// <summary>附件名等次要说明文字；空字符串表示不显示。</summary>
    public string Note { get; init; } = "";

    /// <summary>本条消息携带的附件（气泡里渲染缩略图/文件卡）。</summary>
    public IReadOnlyList<AttachmentItem> Attachments { get; init; } = Array.Empty<AttachmentItem>();

    private FlowDocument? _document;

    /// <summary>助手消息的 Markdown 渲染结果（首次绑定时解析一次）。</summary>
    public FlowDocument Document => _document ??= MarkdownRenderer.ToDocument(Text);

    private string _status = "执行中";

    public string Status
    {
        get => _status;
        private set { _status = value; OnChanged(); }
    }

    private string _result = "";

    public string Result
    {
        get => _result;
        private set { _result = value; OnChanged(); }
    }

    private bool _expanded;

    public bool Expanded
    {
        get => _expanded;
        set { if (_expanded != value) { _expanded = value; OnChanged(); } }
    }

    public void Complete(string result)
    {
        Result = result;
        Status = "完成";
    }

    public void Fail(string result)
    {
        Result = result;
        Status = "失败";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
