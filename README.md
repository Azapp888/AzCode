# AzCode Console (Windows)

Windows 原生端（.NET 8 / WPF）：运行在本机的自动化 Agent。它把自然语言任务交给模型决策，再通过 Windows UI Automation、模拟鼠标键盘与 PowerShell 直接操作这台电脑。

应用名称仍为 **AzCode**。图形界面形态打标签 **magic**，命令行形态打标签 **Listen**——标签用于区分形态，不作为应用显示名。

其余端位于独立分支、功能对等：Android `260912-feat-android-native`、Linux `260912-feat-linux-native`。

## 架构

```
AzCode Console (.NET/WPF)
  ┌────────────────────────────────────────────┐
  │ DeepSeek chat/completions                  │
  │  tools: get_screen/click/type/key/shell…   │
  │ AgentRunner 决策循环                        │
  └───────────────┬────────────────────────────┘
                  │ 直接调用（无中间服务）
                  ▼
  ┌────────────────────────────────────────────┐
  │ WindowsAutomation                          │
  │  UI Automation 读屏 / SendInput 键鼠 /      │
  │  PowerShell 执行                            │
  └────────────────────────────────────────────┘
```

## 前置条件

- Windows 10/11
- .NET 8 SDK（开发）或下载自包含发布包（运行）
- DeepSeek API Key

## 使用

1. 打开 AzCode Console，填写 DeepSeek Key、Base URL、模型与最大步数，点「保存配置」。
2. 输入任务描述，点「运行任务」。
3. 在日志区观察每一步的读屏、决策与执行过程；可随时点「停止」。

配置保存在 `%APPDATA%\AzCode\config.json`。也可用环境变量 `AZCODE_DEEPSEEK_API_KEY` 提供 Key（优先于配置文件）。

## Agent 可用工具

| 工具 | 说明 |
| --- | --- |
| `get_screen` | 读取当前活动窗口的控件树（名称/类型/坐标）与窗口标题 |
| `click` | 按控件名称点击，或按屏幕坐标点击 |
| `type` | 向当前焦点输入文本 |
| `key` | 按下组合键，如 `ctrl+s`、`enter`、`alt+f4`、`win` |
| `shell` | 执行 PowerShell 命令 |
| `search_plugins` / `install_plugin` / `list_installed_plugins` / `set_plugin_enabled` / `remove_plugin` | 插件市场：扫描热门开源插件并一键安装 |
| `github_status` / `github_save_config` | 查看与保存 GitHub 接入状态 |
| `github_list_repos` / `github_get_repo` / `github_list_branches` / `github_list_commits` | 浏览仓库、分支与提交 |
| `github_read_file` / `github_write_file` | 读取与提交仓库文件（写文件自动探测 sha） |
| `github_list_issues` / `github_create_issue` / `github_comment_issue` | 管理 Issue 与评论 |
| `github_list_pulls` / `github_create_pull` / `github_search_repos` | Pull Request 与仓库搜索 |
| `finish` | 结束任务并总结 |

## GitHub 接入

在主界面「GitHub Token / 默认仓库 / 分支」一栏填写后保存即可。Token 属于用户自己的凭据，仅存于本机配置（`%APPDATA%\AzCode\config.json`），不读取任何环境变量或平台内部变量。保存前会调用 GitHub API 校验 Token；Token 需 `repo` scope。

接入后 Agent 可以读取与提交仓库文件、查看提交记录、管理 Issue 与 Pull Request、搜索公开仓库；插件搜索与安装也会自动复用该 Token，可安装私有仓库中的技能。工具集中不包含删除仓库等不可逆操作。

## 降缓存未命中与插件

- **降缓存未命中**（移植自 deepseek-harness）：第 0 条 `system` 为稳定人设，字节不变；技能等运行时上下文单独成一条 `system` 消息，未变时不重复插入、变化时追加到历史末尾；工具定义顺序固定。历史持久化在 `%APPDATA%\AzCode\conversation.json`，append-only 增长以保持前缀缓存温热。实现见 `Services/PromptCache.cs`。
- **内置 ponytail**：首次启动写入「拒绝过度设计」技能，默认启用。
- **内置 impeccable**：首次启动写入「界面打磨」技能，默认启用；移植自 [pbakaus/impeccable](https://github.com/pbakaus/impeccable)（Apache-2.0），按桌面原生场景提炼。
- **插件市场**：模型可搜索 GitHub 上 star 较多的 Agent 技能仓库，一键安装其中的 `SKILL.md`。

## 本轮能力（Windows 端 1.0.0）

### 运行要求

- 开发：.NET 8 SDK；运行 `bin` 下的 apphost 产物需要 .NET 8 **Desktop Runtime**，若不想装运行时，用自包含发布（见「构建」）。
- 配置、会话、记忆、附件、日志全部落在 `%APPDATA%\AzCode\`。

### 模型接入（多厂商 / 多账号 / 思考深度）

- 三类协议适配器，按账号类型路由：**OpenAI 兼容**（DeepSeek、豆包方舟、SiliconFlow、Moonshot、vLLM / LM Studio、任意 baseUrl）、**Anthropic messages**、**Gemini generateContent**。
- 多账号并存：新增（内置常见厂商预设）/ 编辑 / 启用停用 / 删除；密钥只写本机 `config.json`，旧版只有 DeepSeek 字段的配置会自动迁移成一个账号并双向镜像。
- 模型选择：手填、`/models` 拉取、预设；聊天页模型芯片按「账号 → 模型」两级菜单切换并持久化，重启保留。
- 思考深度四档（关闭 / 快速 / 标准 / 深度）按厂商翻译：OpenAI 兼容用 `reasoning_effort`（方舟再加 `thinking.type`）、Anthropic 用 `thinking.budget_tokens`、Gemini 用 `thinkingConfig.thinkingBudget`；网关返回 400/422 时自动去参重试一次，不中断任务。
- 流式：SSE 增量（含 `tool_calls` 分片聚合）驱动聊天页打字机效果，失败回退非流式。

### 会话与长期记忆

- 会话库 `%APPDATA%\AzCode\sessions`：每会话一个 JSON，新建 / 切换 / 重命名 / 删除 / 按首条消息自动标题；旧 `conversation.json` 首次启动自动迁移并保留 `.migrated` 备份。
- 长上下文超过阈值时折叠成一条摘要 `system` 消息（只压一次，保留最近若干轮原文，切点对齐 user 消息以免拆散工具调用）。
- 四类长期记忆（敏感信息 / 使用习惯 / 技能方法 / 个性化）CRUD，通过运行时上下文注入；内容不变不重复追加，保护前缀缓存。

### 附件与多模态

- 拖放、文件选择、`Ctrl+V` 粘贴截图；附件以缩略图/类型角标胶囊展示，可单个移除。
- 正文抽取：docx / xlsx / pptx（`ZipArchive` + `XDocument`）、PDF（PdfPig）、纯文本与常见代码后缀；超长截断并标注。
- 图片走 `image` 内容块、音频走 `audio` 内容块；模型不支持时降级为文字说明并提示，不静默丢附件。

### 原生工具清单

通过 `IAgentToolModule` 反射注册，声明顺序固定（保护提示词前缀缓存），描述与参数为中文：

- 原有：`get_screen`、`click`、`type`、`key`、`shell`、`search_plugins`、`install_plugin`、`list_installed_plugins`、`set_plugin_enabled`、`remove_plugin`、`github_*`、`finish`
- 本轮新增：`scroll`、`drag`、`launch_app`、`list_windows`、`focus_window`、`clipboard_get`、`clipboard_set`、`screenshot`、`wait`

### 悬浮助理与运行日志

- `Ctrl+Alt+Space` 唤出无边框置顶玻璃小窗，输入任务回车即执行，显示流式输出与工具状态，`Esc` 收起，可拖动；热键被占用时只记日志、不影响主窗口。
- 未捕获异常（AppDomain / TaskScheduler / Dispatcher）与关键路径按天写入 `%APPDATA%\AzCode\logs\azcode-yyyyMMdd.log`，设置 → 日志 可查看尾部、复制、清空、打开目录。

## 构建

```powershell
dotnet build src/AzCode.Desktop/AzCode.Desktop.csproj -c Release

dotnet publish src/AzCode.Desktop/AzCode.Desktop.csproj -c Release `
  -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

在非 Windows 主机上交叉编译需追加 `-p:EnableWindowsTargeting=true`。

CI（`.github/workflows/windows.yml`）在 `windows-latest` 上构建并发布自包含单文件 exe，打 `windows-v*` tag 时发布 Release。

## 目录

```
src/AzCode.Desktop/
  App.xaml / MainWindow.xaml        界面
  MainWindow.xaml.cs                配置 / 运行 / 停止
  Models/AppConfig.cs               配置读写
  Models/ChatModels.cs              对话消息模型
  Services/DeepSeekClient.cs        DeepSeek function calling
  Services/AgentRunner.cs           决策循环与工具执行
  Services/GitHubClient.cs          GitHub REST 客户端
  Services/PromptCache.cs           降缓存未命中：稳定前缀 + 运行时上下文追加
  Services/SkillStore.cs            技能持久化 + 内置 ponytail/impeccable + 插件扫描安装
  Services/ConversationStore.cs     会话历史 append-only 持久化
  Services/WindowsAutomation.cs     UI Automation / 键鼠 / PowerShell
.github/workflows/windows.yml
```

## 许可

MIT。DeepSeek 决策循环参考 OpenAI 兼容 function calling 规范实现。
