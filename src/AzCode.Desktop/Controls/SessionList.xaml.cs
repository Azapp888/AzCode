using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Controls;

/// <summary>
/// 侧栏会话列表：展示 <see cref="SessionStore"/> 的会话，负责新建/切换/重命名/删除。
/// 只发事件不碰聊天页，由 MainWindow 决定切换后做什么。
/// </summary>
public partial class SessionList : UserControl
{
    private bool _loading;

    /// <summary>最近一次渲染的快照，内容没变就不重建列表（避免每个回合闪一次淡入动画）。</summary>
    private string _signature = "";

    /// <summary>切换到某个会话（含新建与删除后落回另一会话）。</summary>
    public event Action<string>? SessionSelected;

    public SessionList()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
        Unloaded += (_, _) => SessionStore.Changed -= OnStoreChanged;
        SessionStore.Changed += OnStoreChanged;
    }

    private void OnStoreChanged() => Dispatcher.Invoke(Reload);

    public void Reload()
    {
        var items = SessionStore.List();
        var signature = SessionStore.CurrentId + "#" +
            string.Join("|", items.Select(s => s.Id + s.Title + s.Subtitle));
        if (signature == _signature) return;
        _signature = signature;

        _loading = true;
        List.ItemsSource = items;
        List.SelectedItem = items.FirstOrDefault(s => s.Id == SessionStore.CurrentId);
        _loading = false;
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || List.SelectedItem is not SessionInfo info) return;
        if (info.Id == SessionStore.CurrentId) return;

        SessionStore.Switch(info.Id);
        SessionSelected?.Invoke(info.Id);
    }

    private void List_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => RenameSelected();

    private void RenameItem_Click(object sender, RoutedEventArgs e) => RenameSelected(ItemOf(sender));

    private void DeleteItem_Click(object sender, RoutedEventArgs e) => Delete(ItemOf(sender));

    private static SessionInfo? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as SessionInfo;

    private void RenameSelected() => RenameSelected(List.SelectedItem as SessionInfo);

    private void RenameSelected(SessionInfo? info)
    {
        if (info is null) return;
        var title = Prompt("重命名会话", info.Title);
        if (title is not null) SessionStore.Rename(info.Id, title);
    }

    private void BtnNew_Click(object sender, RoutedEventArgs e)
    {
        var info = SessionStore.New();
        SessionSelected?.Invoke(info.Id);
    }

    private void Delete(SessionInfo? info)
    {
        if (info is null) return;
        if (SessionStore.List().Count <= 1)
        {
            MessageBox.Show("至少保留一个会话。", "AzCode", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show($"删除会话「{info.Title}」？内容不可恢复。", "AzCode",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.OK) return;

        SessionStore.Delete(info.Id);
        SessionSelected?.Invoke(SessionStore.CurrentId);
    }

    /// <summary>极简输入框（WPF 没有内置 InputBox，不值得为一次重命名引依赖）。</summary>
    private static string? Prompt(string title, string initial)
    {
        var window = new Window
        {
            Title = title,
            Width = 380,
            Height = 170,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current?.MainWindow,
        };

        var panel = new Grid { Margin = new Thickness(16, 14, 16, 12) };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var box = new TextBox { Text = initial, Padding = new Thickness(8, 6, 8, 6) };
        var ok = new Button
        {
            Content = "确定",
            Width = 88,
            Height = 30,
            IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        Grid.SetRow(box, 0);
        Grid.SetRow(ok, 1);
        panel.Children.Add(box);
        panel.Children.Add(ok);
        window.Content = panel;

        string? result = null;
        ok.Click += (_, _) =>
        {
            result = box.Text.Trim();
            window.Close();
        };

        window.ShowDialog();
        return string.IsNullOrWhiteSpace(result) ? null : result;
    }
}
