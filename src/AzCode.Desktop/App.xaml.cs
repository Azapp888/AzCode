using System.Windows;
using AzCode.Desktop.Models;
using AzCode.Desktop.Services;

namespace AzCode.Desktop;

public partial class App : Application
{
    public static AppConfig Config { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 先把日志钩子装上，后续任何崩溃都能落到 %APPDATA%\AzCode\logs。
        RuntimeLog.Init();

        Config = AppConfig.Load();
        // 首次运行写入内置技能（幂等）。
        new SkillStore().SeedBuiltins();
        ThemeService.ApplyFromConfig(Config);

        // 记忆总开关与旧单会话数据迁移都在启动时初始化一次。
        MemoryStore.Enabled = Config.MemoryEnabled;
        _ = SessionStore.List();

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
