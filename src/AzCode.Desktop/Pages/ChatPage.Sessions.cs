using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 会话域的界面扩展点：切换/新建会话后重载消息流。
/// </summary>
public partial class ChatPage
{
    /// <summary>切到另一个会话：清掉当前气泡与工具卡，重读该会话历史。</summary>
    public void ReloadSession()
    {
        EndStream("");
        RemoveTyping();
        _openTools.Clear();
        _items.Clear();
        LoadHistory();
    }

    /// <summary>新建一个空会话并切过去。</summary>
    public void NewConversation()
    {
        SessionStore.New();
        ReloadSession();
        TxtTask.Clear();
    }
}
