using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AzCode.Desktop.Models;
using AzCode.Desktop.Pages;
using AzCode.Desktop.Services;
using AzCode.Desktop.Views;

namespace AzCode.Desktop;

/// <summary>
/// 桌面端外壳：自绘标题栏 + 左侧常驻导航 + 右侧内容区。
/// 对应 Android 端的 DrawerLayout + 各 Activity，桌面改用导航切换内容区。
/// 窗口材质由 <see cref="WindowBackdrop"/> 提供：Win11 Mica / Win10 Acrylic / 纯色兜底。
/// </summary>
public partial class MainWindow : Window
{
    private readonly AppConfig _cfg = App.Config;
    private readonly Dictionary<string, UserControl> _pages = new();
    private readonly GlobalHotkey _hotkey = new();
    private AssistWindow? _assist;
    private bool _ready;

    public MainWindow()
    {
        InitializeComponent();

        ThemeService.Changed += mode => Dispatcher.Invoke(() =>
        {
            TxtTheme.Text = mode == AppThemeMode.Dark ? "亮色" : "暗色";
            ApplyBackdrop();
        });
        TxtTheme.Text = ThemeService.Current == AppThemeMode.Dark ? "亮色" : "暗色";

        // Mica/Acrylic 需要真实句柄；SourceInitialized 在窗口创建后、显示前触发。
        SourceInitialized += (_, _) =>
        {
            ApplyBackdrop();
            RegisterHotkey();
        };

        Closed += (_, _) => _hotkey.Dispose();

        // 切会话后重载聊天页（会话本体由 SessionStore 管，聊天页只负责显示）。
        Sessions.SessionSelected += _ =>
        {
            NavChat.IsChecked = true;
            if (_pages.TryGetValue("chat", out var page) && page is ChatPage chat) chat.ReloadSession();
        };

        _ready = true;
        Navigate("chat");

        // 版本号以程序集为准，界面文字只是初值。
        TxtVersion.Text = "magic " + (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0");
    }

    /// <summary>
    /// 套用窗口材质：有材质时窗口透明、由 Root 的半透明底透出 Mica/Acrylic；
    /// 没有材质（老系统或全部调用失败）时退回主题纯色，避免出现黑窗。
    /// </summary>
    private void ApplyBackdrop()
    {
        var dark = ThemeService.Current == AppThemeMode.Dark;
        var kind = WindowBackdrop.Apply(this, dark);

        if (kind == WindowBackdrop.BackdropKind.Solid)
        {
            Background = (Brush)FindResource("Surface.Background");
            Root.SetResourceReference(Border.BackgroundProperty, "Surface.Background");
        }
        else
        {
            Background = Brushes.Transparent;
            Root.SetResourceReference(Border.BackgroundProperty, "Mica.Tint");
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)    {
        if (!_ready || sender is not FrameworkElement el) return;
        Navigate(el.Tag as string ?? "chat");
    }

    /// <summary>供子页面请求切换导航（如设置页跳转技能 / GitHub）。</summary>
    public void ShowPage(string tag)
    {
        switch (tag)
        {
            case "memory": NavMemory.IsChecked = true; break;
            case "skills": NavSkills.IsChecked = true; break;
            case "github": NavGithub.IsChecked = true; break;
            case "settings": NavSettings.IsChecked = true; break;
            default: NavChat.IsChecked = true; break;
        }
    }

    /// <summary>输入区模型 chip 的跳转目标。</summary>
    public void ShowSettings() => ShowPage("settings");

    private void Navigate(string tag)
    {
        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "memory" => new MemoryPage(),
                "skills" => new SkillsPage(_cfg),
                "github" => new GithubPage(_cfg),
                "settings" => new SettingsPage(_cfg),
                _ => new ChatPage(_cfg),
            };
            _pages[tag] = page;
        }

        ContentHost.Content = page;
        AnimateIn(page);
    }

    /// <summary>页面切换动效：淡入 + 轻微上移，180~220ms，原生 Fluent 节奏。</summary>
    private static void AnimateIn(UIElement page)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        page.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });

        if (page.RenderTransform is not TranslateTransform slide)
        {
            slide = new TranslateTransform();
            page.RenderTransform = slide;
        }
        slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    /// <summary>注册悬浮助理热键 Ctrl+Alt+Space；被占用时只记日志，不影响主窗口。</summary>
    private void RegisterHotkey()
    {
        _hotkey.Pressed += ToggleAssist;
        if (_hotkey.Register(this, ModifierKeys.Control | ModifierKeys.Alt, Key.Space))
        {
            RuntimeLog.Info("全局热键 Ctrl+Alt+Space 已注册");
            return;
        }

        RuntimeLog.Warn("全局热键 Ctrl+Alt+Space 注册失败（可能被其它程序占用）");
    }

    private void ToggleAssist()
    {
        try
        {
            if (_assist is null)
            {
                _assist = new AssistWindow();
                _assist.Closed += (_, _) => _assist = null;
            }

            if (_assist.IsVisible)
            {
                _assist.Hide();
                return;
            }

            _assist.ShowForInput();
        }
        catch (Exception ex)
        {
            RuntimeLog.Error("MainWindow.ToggleAssist", ex);
        }
    }

    private void BtnNewChat_Click(object sender, RoutedEventArgs e)
    {
        NavChat.IsChecked = true;

        if (_pages.TryGetValue("chat", out var page) && page is ChatPage chat)
        {
            chat.NewConversation();
            Sessions.Reload();
        }
        else
        {
            Navigate("chat");
        }
    }

    private void BtnTheme_Click(object sender, RoutedEventArgs e) => ThemeService.Toggle();

    private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnMax_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
