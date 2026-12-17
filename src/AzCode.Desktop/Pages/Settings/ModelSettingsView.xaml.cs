using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AzCode.Desktop.Controls;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services;
using AzCode.Desktop.Services.Llm;

namespace AzCode.Desktop.Pages;

/// <summary>
/// 设置 → 模型：多厂商账号管理（增删改、测试连接、拉取模型）、四档思考深度、
/// 对话参数与外观。账号数据走 AppConfig.Providers.cs，UI 只在当前选中的账号上读写。
/// </summary>
public partial class ModelSettingsView : UserControl, ISettingsSection
{
    private readonly AppConfig _cfg;
    private readonly SkillStore _skills = new();
    private bool _loading;

    public ModelSettingsView(AppConfig cfg)
    {
        _cfg = cfg;
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        Refresh();
    }

    private ProviderAccount? Selected => ListProviders.SelectedItem as ProviderAccount;

    public void Refresh()
    {
        _cfg.EnsureProviders();
        _loading = true;
        ListProviders.ItemsSource = null;
        ListProviders.ItemsSource = _cfg.Providers;
        ListProviders.SelectedItem = _cfg.ActiveProvider();
        _loading = false;

        ShowProvider(_cfg.ActiveProvider());

        ChipThinkOff.IsChecked = _cfg.Thinking == ThinkingLevel.Off;
        ChipThinkFast.IsChecked = _cfg.Thinking == ThinkingLevel.Fast;
        ChipThinkStandard.IsChecked = _cfg.Thinking == ThinkingLevel.Standard;
        ChipThinkDeep.IsChecked = _cfg.Thinking == ThinkingLevel.Deep;

        TxtTemp.Text = _cfg.Temperature.ToString(CultureInfo.InvariantCulture);
        TxtMaxSteps.Text = _cfg.MaxSteps.ToString();
        TxtPrompt.Text = _cfg.SystemPrompt;
        TxtVersion.Text = "magic " + (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.1.0");

        var all = _skills.All();
        var on = all.Count(s => s.Enabled);
        TxtSkillsValue.Text = $"已启用 {on} / {all.Count}";
        TxtGithubValue.Text = _cfg.GitHubConfigured ? $"已连接 @{_cfg.GitHubLogin}" : "未连接，点此填写 Token";

        var dark = ThemeService.Current == AppThemeMode.Dark;
        ChipLight.IsChecked = !dark;
        ChipDark.IsChecked = dark;
    }

    private void ShowProvider(ProviderAccount provider)
    {
        _loading = true;
        TxtName.Text = provider.Name;
        TxtBase.Text = provider.BaseUrl;
        TxtKey.Password = provider.ApiKey;
        TxtModel.Text = provider.Model;
        ChipEnabled.IsChecked = provider.Enabled;

        ChipOpenAi.IsChecked = provider.Kind == ProviderKind.OpenAi;
        ChipAnthropic.IsChecked = provider.Kind == ProviderKind.Anthropic;
        ChipGemini.IsChecked = provider.Kind == ProviderKind.Gemini;

        ComboModels.ItemsSource = provider.Models;
        ComboModels.SelectedItem = provider.Models.Contains(provider.Model) ? provider.Model : null;
        _loading = false;
    }

    /// <summary>把界面上的编辑写回账号对象（不落盘）。</summary>
    private void ReadEditors(ProviderAccount provider)
    {
        provider.Name = string.IsNullOrWhiteSpace(TxtName.Text) ? "未命名账号" : TxtName.Text.Trim();
        provider.BaseUrl = TxtBase.Text.Trim();
        provider.ApiKey = TxtKey.Password.Trim();
        provider.Enabled = ChipEnabled.IsChecked == true;

        if (ChipAnthropic.IsChecked == true) provider.Kind = ProviderKind.Anthropic;
        else if (ChipGemini.IsChecked == true) provider.Kind = ProviderKind.Gemini;
        else provider.Kind = ProviderKind.OpenAi;

        var model = TxtModel.Text.Trim();
        if (model.Length > 0)
        {
            provider.Model = model;
            if (!provider.Models.Contains(model)) provider.Models.Add(model);
        }
    }

    private void RememberModel(ProviderAccount provider)
    {
        var model = TxtModel.Text.Trim();
        if (model.Length == 0) return;
        if (!provider.Models.Contains(model)) provider.Models.Add(model);
    }

    // ==================== 账号操作 ====================

    private void ListProviders_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Selected is not { } provider) return;
        _cfg.SelectProvider(provider.Id);
        _cfg.Save();
        ShowProvider(provider);
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var preset in ProviderPresets.All)
        {
            var item = new MenuItem { Header = $"{preset.Name}（{preset.Hint}）" };
            item.Click += (_, _) =>
            {
                var account = ProviderPresets.Create(preset);
                account.Name = UniqueName(preset.Name);
                _cfg.Providers.Add(account);
                _cfg.SelectProvider(account.Id);
                _cfg.Save();
                Refresh();
                ListProviders.SelectedItem = account;
                TxtStatus.Text = $"已新增账号「{account.Name}」，填入 API Key 后点“测试连接”。";
            };
            menu.Items.Add(item);
        }

        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    private string UniqueName(string baseName)
    {
        var name = baseName;
        var index = 2;
        while (_cfg.Providers.Any(p => p.Name == name)) name = $"{baseName} {index++}";
        return name;
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } provider) return;
        if (_cfg.Providers.Count <= 1)
        {
            TxtStatus.Text = "至少保留一个账号：请先新增其它账号再删除。";
            return;
        }

        _cfg.Providers.Remove(provider);
        _cfg.ActiveProviderId = (_cfg.Providers.FirstOrDefault(p => p.Enabled) ?? _cfg.Providers[0]).Id;
        _cfg.Save();
        Refresh();
        TxtStatus.Text = $"已删除账号「{provider.Name}」。";
    }

    private void BtnActivate_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } provider) return;
        ReadEditors(provider);
        _cfg.SelectProvider(provider.Id);
        _cfg.Save();
        TxtStatus.Text = $"当前账号：{provider.Name} · 模型 {_cfg.Model}";
        Refresh();
    }

    private void BtnSaveAccount_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } provider) return;
        ReadEditors(provider);
        if (provider.Id == _cfg.ActiveProviderId && provider.Model.Length > 0) _cfg.Model = provider.Model;
        _cfg.Save();
        TxtStatus.Text = $"账号「{provider.Name}」已保存。";
        Refresh();
    }

    private void ComboModels_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ComboModels.SelectedItem is not string model) return;
        TxtModel.Text = model;
    }

    /// <summary>密钥明文/掩码切换：PasswordBox 的 PasswordChar 置 0 即为明文。</summary>
    private void KeyShow_Click(object sender, RoutedEventArgs e) =>
        TxtKey.PasswordChar = ChipKeyShow.IsChecked == true ? '\0' : '●';

    private void Kind_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is not FrameworkElement el) return;
        TxtBaseHint.Text = (el.Tag as string) switch
        {
            "anthropic" => "Anthropic：填 https://api.anthropic.com，程序自动补 /v1/messages。",
            "gemini" => "Gemini：填 https://generativelanguage.googleapis.com，程序自动补 /v1beta/models。",
            _ => "OpenAI 兼容：填到 /v1，例如 https://api.deepseek.com/v1。",
        };
    }

    private async void BtnTest_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } provider) return;
        ReadEditors(provider);
        _cfg.Save();

        TxtStatus.Text = "正在测试连接…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            TxtStatus.Text = await LlmProbe.TestAsync(_cfg, provider, cts.Token);
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "连接失败：" + LlmErrors.Friendly(ex);
        }
    }

    private async void BtnFetchModels_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } provider) return;
        ReadEditors(provider);
        _cfg.Save();

        TxtStatus.Text = "正在拉取模型列表…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var models = await LlmProbe.ListModelsAsync(provider, cts.Token);
            if (models.Count == 0)
            {
                TxtStatus.Text = "接口没有返回模型列表，可手填模型名。";
                return;
            }

            var existing = new HashSet<string>(provider.Models);
            var fresh = models.Where(m => !existing.Contains(m)).ToList();
            if (fresh.Count == 0)
            {
                TxtStatus.Text = $"服务端返回 {models.Count} 个模型，都已在列表中。";
                return;
            }

            var picked = ModelPickerDialog.Show(Window.GetWindow(this), models, existing);
            if (picked.Count == 0)
            {
                TxtStatus.Text = "已取消，未添加模型。";
                return;
            }

            foreach (var model in picked)
                if (!provider.Models.Contains(model))
                    provider.Models.Add(model);

            _cfg.Save();
            ShowProvider(provider);
            TxtStatus.Text = $"已添加 {picked.Count} 个模型（服务端共 {models.Count} 个），可在“模型”下拉里选择。";
        }
        catch (Exception ex)
        {
            TxtStatus.Text = "拉取失败：" + LlmErrors.Friendly(ex);
        }
    }

    private void Thinking_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not FrameworkElement el) return;
        _cfg.Thinking = (el.Tag as string) switch
        {
            "off" => ThinkingLevel.Off,
            "fast" => ThinkingLevel.Fast,
            "deep" => ThinkingLevel.Deep,
            _ => ThinkingLevel.Standard,
        };
        _cfg.Save();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (double.TryParse(TxtTemp.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var temp) && temp is >= 0 and <= 2)
            _cfg.Temperature = temp;
        _cfg.MaxSteps = int.TryParse(TxtMaxSteps.Text.Trim(), out var steps) && steps >= 0 ? steps : 0;
        _cfg.SystemPrompt = TxtPrompt.Text.Trim();

        if (Selected is { } provider)
        {
            RememberModel(provider);
            ReadEditors(provider);
        }

        _cfg.Save();
        TxtStatus.Text = $"配置已保存：{AppConfig.ConfigPath}";
        Refresh();
    }

    private void ThemeLight_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.Apply(AppThemeMode.Light);
        Refresh();
    }

    private void ThemeDark_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.Apply(AppThemeMode.Dark);
        Refresh();
    }

    private void OpenSkills_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.ShowPage("skills");

    private void OpenGithub_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.ShowPage("github");
}
