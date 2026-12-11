using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Services;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 记忆页：分类筛选 + 增删改。<see cref="MemoryStore"/> 负责持久化，
/// 注入走 PromptCache.Memory.cs 的钩子，本页只管界面。
/// </summary>
public partial class MemoryPage : UserControl
{
    private readonly ObservableCollection<MemoryEntry> _items = new();
    private bool _loading;
    private MemoryCategory? _filter;

    public MemoryPage()
    {
        InitializeComponent();
        List.ItemsSource = _items;
        Loaded += (_, _) => Reload();
        TxtNew.TextChanged += (_, _) =>
            TxtNewHint.Visibility = string.IsNullOrEmpty(TxtNew.Text) ? Visibility.Visible : Visibility.Collapsed;
        Reload();
    }

    private MemoryEntry? Selected => List.SelectedItem as MemoryEntry;

    public void Reload()
    {
        _loading = true;
        var all = MemoryStore.All();
        _items.Clear();
        foreach (var entry in all.Where(e => _filter is null || e.Category == _filter))
            _items.Add(entry);

        TxtCount.Text = $"{all.Count} 条";
        TxtEmpty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (Selected is null) EditPanel.Visibility = Visibility.Collapsed;
        _loading = false;
    }

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement el) return;
        _filter = (el.Tag as string) switch
        {
            "sensitive" => MemoryCategory.Sensitive,
            "habit" => MemoryCategory.Habit,
            "method" => MemoryCategory.Method,
            "personal" => MemoryCategory.Personal,
            _ => null,
        };
        if (IsLoaded) Reload();
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (Selected is not { } entry)
        {
            EditPanel.Visibility = Visibility.Collapsed;
            return;
        }

        TxtEdit.Text = entry.Text;
        EditPanel.Visibility = Visibility.Visible;
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var text = TxtNew.Text.Trim();
        if (text.Length == 0) return;

        MemoryStore.Add(_filter ?? MemoryCategory.Personal, text);
        TxtNew.Clear();
        Reload();
    }

    private void BtnSaveEdit_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } entry) return;
        var text = TxtEdit.Text.Trim();
        if (text.Length == 0) return;

        MemoryStore.Update(entry.Id, entry.Category, text);
        Reload();
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } entry) return;
        MemoryStore.Remove(entry.Id);
        EditPanel.Visibility = Visibility.Collapsed;
        Reload();
    }
}
