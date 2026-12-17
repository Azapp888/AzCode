# AzCode Console (Windows)

Windows 原生端（.NET 8 / WPF）：运行在本机的自动化 Agent。它把自然语言任务交给模型决策，再通过 Windows UI Automation、模拟鼠标键盘与 PowerShell 直接操作这台电脑。

应用名称仍为 **AzCode**。图形界面形态打标签 **magic**，命令行形态打标签 **Listen**——标签用于区分形态，不作为应用显示名。

其余端位于独立分支、功能对等：Android `260912-feat-android-native`、Linux `260912-feat-linux-native`。

## 架构

```
AzCode Desktop (.NET 8 / WPF)
  +----------------------------------------------+
  | LlmRouter -> OpenAI 兼容 / Anthropic / Gemini |
  |  tools: 34 个（读屏/键鼠/窗口/剪贴板/截图…）    |
  |  AgentRunner 决策循环（SSE 流式 + 工具分片聚合）|
  +---------------+------------------------------+
                  | 直接调用（无中间服务）
                  v
  +----------------------------------------------+
  | WindowsAutomation                            |
  |  UI Automation 读屏 / SendInput 键鼠与滚轮拖拽 |
  |  窗口枚举聚焦 / 剪贴板 / GDI 截图 / PowerShell |
  +----------------------------------------------+
```

## 前置条件

- Windows 10/11
- .NET 8 SDK（开发）或自包含发布包（运行，见「构建」）
- 任一厂商的 API Key（DeepSeek / 豆包方舟 / SiliconFlow / Moonshot / Anthropic / Gemini / 本地 vLLM、LM Studio…）

## 使用

1. **设置 → 模型**：新增厂商账号（内置常见厂商预设，或手填 Base URL + Key），拉取或手填模型，
   选择思考深度（关闭 / 快速 / 标准 / 深度），点「保存配置」。
2. **对话页**：输入任务，`Enter` 发送、`Shift+Enter` 换行；执行中圆形按钮变「停止」。
   每一步的工具调用以可展开卡片显示（参数 / 结果），助手消息按 Markdown 渲染。
3. **附件**：直接把文件拖进窗口、点输入区回形针选择、或 `Ctrl+V` 粘贴截图。
4. **悬浮助理**：`Ctrl+Alt+Space` 唤出置顶小窗，随手输入任务；`Esc` 收起，可拖动。
5. **侧栏**：对话 / 记忆 / 技能 / GitHub / 设置；会话列表支持新建、切换、悬停重命名与删除。

配置保存在 `%APPDATA%\AzCode\config.json`，其余数据见「存储位置」。

## Agent 可用工具（共 34 个）

工具由 `IAgentToolModule` 实现类反射注册（`Services/ToolModule.cs` 的 `ToolRegistry`），
模块按类型全名排序、模块内按声明顺序展开，**顺序固定**以保护提示词前缀缓存；描述与参数为中文，
失败统一返回 `{"ok":false,"error":"中文原因"}`。

- 核心模块 `Services/Tools/CoreTools.cs`：25 个
- 原生桌面模块 `Services/NativeTools.cs`：9 个

### 核心工具（25）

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

### 原生桌面工具（9）

| 工具 | 参数 | 说明 |
| --- | --- | --- |
| `scroll` | `x?` `y?` `notches=3` | 在窗口坐标处滚动滚轮；正数向下、负数向上，省略坐标则在当前位置滚动 |
| `drag` | `x1` `y1` `x2` `y2` `steps=14` | 按住左键从起点拖到终点（滑块、选文本、移动文件） |
| `launch_app` | `target` `args?` `workdir?` `wait_ms=1500` | 启动程序或打开文件/文件夹，可等待主窗口出现 |
| `list_windows` | `limit=40` | 列出可见顶层窗口（句柄、标题、进程、是否最小化） |
| `focus_window` | `handle?` `title?` `maximize?` | 把窗口带到前台，可顺便最大化；`handle` 与 `title` 二选一 |
| `clipboard_get` | — | 读取剪贴板文本 |
| `clipboard_set` | `text` | 写入剪贴板文本 |
| `screenshot` | `path?` `handle?` `title?` | 截图保存 PNG 并返回路径与尺寸；省略 `handle/title` 截全屏，默认落 `%APPDATA%\AzCode\shots` |
| `wait` | `ms`（≤10000） | 等待若干毫秒，等界面加载 |

截图实现为原生 GDI：`PrintWindow(PW_RENDERFULLCONTENT)` 优先，失败回退 `BitBlt`。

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
- 模型选择：手填、`/models` 拉取、预设；拉取后弹出勾选列表（已添加的不再重复勾选，可全选/全不选），确认才写入账号的模型列表。聊天页模型芯片按「账号 → 模型」两级菜单切换并持久化，重启保留。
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

## 存储位置（全部在 `%APPDATA%\AzCode`）

| 路径 | 内容 |
| --- | --- |
| `config.json` | 配置：厂商账号与密钥、模型、思考深度、界面主题、系统提示词、GitHub Token、热键等 |
| `sessions\` | 会话库：每会话一个 JSON，`index.json` 记当前会话与索引；首次启动会把旧 `conversation.json` 迁移进来并保留 `.migrated` 备份 |
| `skills.json` | 技能库（内置 ponytail / impeccable + 安装的插件） |
| `memory.json` | 长期记忆（敏感信息 / 使用习惯 / 技能方法 / 个性化） |
| `attachments\` | 附件缓存与缩略图 |
| `logs\azcode-yyyyMMdd.log` | 运行日志（按天），未捕获异常带堆栈 |
| `shots\` | `screenshot` 工具的默认输出目录 |

API Key 也可用环境变量 `AZCODE_DEEPSEEK_API_KEY` 提供（优先于配置文件里的 DeepSeek 账号）。

## 已知限制与坑

以下都是本轮实测出来的，改代码前先看这一节。

### 资源键同名会让 `DynamicResource` 取错类型（踩过两次，启动即崩）

WPF 合并字典里**后合并的同名键胜出**。`Resources/Theme/Light|Dark.xaml` 里的颜色画刷与
`Resources/Controls/Basics.xaml` 里的 TextBlock 样式一度同名：

- `Text.Secondary` / `Text.Caption` 既是画刷又（曾）是样式键 → `Foreground="{DynamicResource Text.Secondary}"`
  取到的是 `Style`，抛「System.Windows.Style 不是属性 Foreground 的有效值」，窗口在首次布局时直接崩溃。
- 同一教训：`Scroll.Thumb` 同时被当作 `Thumb` 样式与画刷，滚动条一出现就崩。

现状：文本样式已改名 **`Text.Muted`**（13sp 次要文字）/ **`Text.Hint`**（12sp 说明文字），
滚动条滑块样式改名为 **`ScrollBar.Thumb`**，画刷继续沿用 DESIGN.md 的令牌名。
**新增资源键必须避开与 `Theme/*.xaml` 同名**（`Text.*`、`Surface.*`、`Stroke.*`、`Brand.*`、`Status.*`…）。

### 截图

- 实现为原生 GDI：`PrintWindow(PW_RENDERFULLCONTENT)` 优先，失败回退 `BitBlt`；按窗口截时可传 `handle`/`title`。
- 受保护内容、DWM 独占或最小化窗口可能只得到黑图。这种情况返回中文 `{"ok":false,...}`，**不会假成功**。
- 未参与 DWM 合成的隐藏桌面同样截不到真实画面（取证时用离屏渲染代替）。

### 输入与热键

- `scroll` / `drag` 会移动**真实光标**，并可能抢走焦点；需要“恢复原状”只能由调用方自己记位置。
- 悬浮助理默认热键 `Ctrl+Alt+Space` 只绑一个组合：被其它程序占用时**静默降级**（不弹错、不影响主窗），
  状态显示在「设置 → 日志」的「热键状态」。实测本机该组合已被占用，显示为
  `注册失败（可能被其它程序占用）`。
  **产品建议（非缺陷）**：后续可在冲突时引导用户改键（设置里给一个可编辑的热键输入 + 冲突检测），
  而不是只把状态写在日志页。

### 窗口材质

- Mica 依赖 DWM：Win11（22H2+ 用 `SYSTEMBACKDROP_TYPE`，21H2 用 host backdrop）生效；
  Win10 回退 Acrylic（`ACCENT_ENABLE_ACRYLICBLURBEHIND`），再不行退回主题纯色。
- 离屏渲染类截图看不到 Mica（合成由 DWM 完成），要验证材质得查 DWM 属性而不是看图。

### 上下文与附件

- 长上下文**只压一次**：`ContextCompressor` 首次把旧历史折叠成一条摘要后，历史再长也不会继续折叠；
  需要持续压缩要另行放宽阈值/触发条件。
- `ContentPart.Text`（尺寸/大小摘要）目前只写不读：三家适配器的 image/audio 分支都不读它，属“带上无害”，
  不是可删成员。
- `AttachmentStore.Notice` 是静态事件，`AttachmentBar` 构造时 `+=` 且未退订；当前单页实例下无副作用，
  将来若出现多页面或重建 AttachmentBar，会重复提示（那时改弱引用或显式退订）。
- PDF 只抽文本层，不渲染版式；扫描件没有 OCR，得不到文字。

### 日志页与大文件

- 日志正文**软换行**（不再被右边缘裁掉），打开或点「刷新」即停在**最新一行**，页脚显示 `路径 · 大小 · 行数`。
- 超过 2 MB 的日志只读末尾 500 KB（按字节 seek，并丢掉开头被切断的半行），页脚标注
  `仅显示最近 500 KB（N 行）`；行数只统计实际显示的内容，不假装是全文件行数。
- 所以「看不到最早的行」是设计行为、不是丢日志：完整文件仍在 `%APPDATA%\AzCode\logs\`，
  点「打开目录」用编辑器查看即可。

### 1.0.0 已修掉的视觉问题（留档，避免重复排查）

| 问题 | 现状 |
| --- | --- |
| 用户气泡多附件换行留白、文件名折行 | 附件条改等宽三列（`WrapPanel ItemWidth=88`，气泡 MaxWidth 300 正好 3 张），1/2/3/6 张都不留半行；名称单行省略，完整名在 ToolTip |
| 引用块只有斜体，与强调斜体难区分 | 改为左侧 3px 引导条（`Text.Caption`）+ 左内缩 10 + 斜体；多行引用与引用内列表都覆盖，行高随内容撑开 |
| 附件缩略图直角与卡片圆角不贴合 | 改用 `Rectangle RadiusX/Y=6` + `ImageBrush`（`Border.ClipToBounds` 不认 `CornerRadius`） |
| 日志正文不换行被右裁、打开停在文件头 | 见上一节「日志页与大文件」 |

### 本轮未覆盖

- 无 OCR、无语音输入/转写；文生图、Office 文档生成、Listen CLI 形态都不在本轮范围。
- 真实厂商 API 只用本地假网关验证过；Anthropic / Gemini 的线上密钥调用未实测。

### 运行要求（本机实测）

- 本机只装了 .NET 9 运行时，直接双击 `bin` 下的 apphost 产物会提示安装 .NET 8 Desktop Runtime。
  开发/冒烟请用 SDK 自带运行时：

  ```powershell
  & "$env:USERPROFILE\.dotnet8\dotnet.exe" artifacts\integration\bin\AzCode.Desktop\release\AzCode.Desktop.dll
  ```

- 对外发布走自包含单文件（见下节「构建」），不依赖目标机预装运行时。

## 构建

```powershell
dotnet build src/AzCode.Desktop/AzCode.Desktop.csproj -c Release

dotnet publish src/AzCode.Desktop/AzCode.Desktop.csproj -c Release `
  -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

在非 Windows 主机上交叉编译需追加 `-p:EnableWindowsTargeting=true`。

CI（`.github/workflows/windows.yml`）在 `windows-latest` 上安装 WiX，调用同一个打包脚本产出 MSI + zip + 校验文件；
打 `windows-v*` tag 时把三件套挂到 Release。

## 安装包（MSI / 便携 zip）

```powershell
# 需要 .NET 8 SDK 与 WiX 5：
#   dotnet tool install --global wix
#   wix extension add --global WixToolset.UI.wixext/5.0.2
pwsh installer/build-installer.ps1
```

一次产出（落在 `dist/`，已被 `.gitignore` 忽略）：

| 产物 | 说明 |
| --- | --- |
| `AzCode-1.0.0-win-x64.msi` | 安装包（约 53 MB）：**per-user 安装，不需要管理员**；开始菜单快捷方式、ARP 卸载项、图标、许可页（内嵌 LICENSE）；可用 `INSTALLDIR=` 改安装目录 |
| `AzCode-1.0.0-win-x64.zip` | 便携版，解压即用（zip 根就是 `AzCode.Desktop.exe`） |
| `SHA256SUMS.txt` | 标准 `sha256sum` 格式，两条记录对应 MSI 与 zip |

```powershell
# 静默安装到自定义目录 / 卸载
msiexec /i dist\AzCode-1.0.0-win-x64.msi /qn INSTALLDIR="D:\Apps\AzCode"
msiexec /x dist\AzCode-1.0.0-win-x64.msi /qn
```

卸载只删程序目录与开始菜单快捷方式，**`%APPDATA%\AzCode` 里的配置、会话、技能、记忆、日志都会保留**。
细节与踩坑见 [`installer/README.md`](./installer/README.md)。

## 目录

```
src/AzCode.Desktop/
  App.xaml(.cs)                      应用入口：加载配置、播种内置技能、应用主题
  MainWindow.xaml(.cs)               外壳：自绘标题栏、5 项导航、页面切换动效、窗口材质
  Models/
    AppConfig.cs + AppConfig.*.cs    配置读写（partial：各域自持配置段）
    ChatModels.cs / ContentPart.cs   对话消息与多模态内容块
    ChatItem.cs / Attachment.cs      界面数据项
    Providers.cs                     厂商账号与模型
  Services/
    AgentRunner.cs                   决策循环（只依赖 ILlmClient 与 ToolRegistry）
    ToolModule.cs                    工具扩展缝：IAgentToolModule + 反射注册
    Tools/CoreTools.cs               核心工具 25 个
    NativeTools.cs                   原生桌面工具 9 个
    Llm/                             ILlmClient、OpenAI 兼容 / Anthropic / Gemini、SSE
    LlmRouter.cs                     按账号协议路由
    PromptCache(.Memory).cs          稳定前缀 + 运行时上下文（技能/记忆）
    SessionStore.cs                  会话库（sessions/）
    ContextCompressor.cs             长上下文一次性折叠
    MemoryStore.cs                   长期记忆（memory.json）
    AttachmentStore.cs               附件载入、缩略图、多模态块组装
    TextExtract/DocumentText.cs      docx/xlsx/pptx/pdf/文本抽取
    WindowsAutomation.cs             UIA 读屏、键鼠、滚动拖拽、窗口、剪贴板、截图、PowerShell
    GlobalHotkey.cs / RuntimeLog.cs  全局热键 / 按天运行日志
    WindowBackdrop.cs / ThemeService.cs   Mica/Acrylic 材质 / 明暗主题切换
    GitHubClient.cs / SkillStore.cs / ConversationStore.cs
  Controls/                          AttachmentBar / AttachmentCard / ModelPicker / ModelPickerDialog / SessionList / MarkdownRenderer
  Pages/                             ChatPage(+.Attachments/.Sessions) / MemoryPage / SkillsPage / GithubPage / LogsPage
  Pages/Settings/                    分节宿主 + Model / Memory / Logs 三个视图
  Views/AssistWindow.xaml            悬浮助理小窗
  Resources/Theme|Controls           明暗令牌 / 图标 / 控件样式
.github/workflows/windows.yml        CI：构建 + 自包含发布 + tag 发版
```

## 许可

MIT。DeepSeek 决策循环参考 OpenAI 兼容 function calling 规范实现。
