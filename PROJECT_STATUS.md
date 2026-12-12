# AzCode 开发进度与注意事项（交接文档）

> 更新时间：2026-12-12（Windows 端 1.0.0 交付）
> 当前暂缓 GenOffice 文档集成方向。本文汇总已完成任务、关键决策与踩坑记录，便于日后恢复开发。
> Android 端最新提交：`7e6460d`（v1.8.0 / versionCode 45，已推送 `260912-feat-android-native`）。
> Windows 端：`260912-feat-windows-client`，1.0.0，按域分提交并逐条记录（见第 7 节）。

---

## 1. 项目概况

AzCode 是一个多端本地自动化 Agent：把自然语言任务交给大模型决策，再直接操作用户设备（读屏、键盘鼠标、shell 等）。应用显示名统一为 **AzCode**；GUI 形态打标签 **magic**、CLI 形态打标签 **Listen**（标签仅用于区分形态）。

| 端 | 分支 | 技术栈 | 说明 |
|----|------|--------|------|
| Windows | `260912-feat-windows-client` | .NET 8 / WPF | UI Automation + SendInput + PowerShell |
| Android | `260912-feat-android-native` | Kotlin / 原生 | 无障碍服务 + Shizuku/Root + Termux |
| Linux | `260912-feat-linux-native` | magic(GUI) / Listen(CLI) | 功能对等 |
| 主分支 | `main` | 文档 | 三端说明与命名规范 |

Git 仓库：`https://github.com/Azapp888/AzCode`

---

## 2. 已完成任务

### 2.1 Android 端（本阶段主线）

按版本倒序，均为已提交并推送的状态：

- **1.8.0 / 45**（`7e6460d`）桥接 GenOffice MCP：新增 `GenOfficeMcp`、`GenOfficeConfig`、「设置 → GenOffice」页、`genoffice_status` / `genoffice_document` 工具、文档卡片与逐页预览。详见第 3 节。
- **1.7.0 / 44**（`8fd8264`）LaTeX 兼容层：`normalizeLatex` 整段扫描，统一 `\(...\)` / `\[...\]` / `$...$` / `$$...$$`；新增 `sanitizeMath`（去掉 `\\[2ex]`、`\normalsize` 等 jlatexmath 不支持写法）；问答面板标题包进 `MaxHeightScrollView` 可滚动。
- **1.6.9 / 43**（`1b53d75`）思考深度白色圆球加大（`thumbRadius 18.5dp`），并用自定义玻璃卡片 `Dialog` 替换安卓原生弹窗（`dialog_depth_confirm.xml`）。
- **1.6.8 / 42**（`adf2cb3`）历史压缩一次性折叠为单条摘要，避免反复触发。
- **1.6.7 / 41**（`72553e1`）侧边栏美化。
- **1.6.6 / 40**（`e357edc`）消除切换会话卡顿（批量渲染 + 挂起布局）。
- **1.6.5 / 39**（`c4633d5`）修复闪退并补齐运行日志（全局 `CrashLog` + 关键路径 `runCatching` + `canShowUi()`）。
- **1.6.3 / 37**（`cccc470`）全应用统一 LaTeX 公式渲染（所有文本面）。
- **1.6.0**（`07b34da`）修复行内公式不渲染，技能支持自定义。
- **1.5.0 及更早**：接入 LaTeX（`ext-latex` + `jlatexmath-android`）、LLM 适配器重构（按厂商翻译请求）、豆包液态玻璃改版。

核心架构约定（Android）：
- 适配器：`BaseAdapter` 暴露 `translateRequest` / `translateResponse`（含 `translateStreamChunk`）；`LLMService` 按 `model` 路由到适配器。
- 思考参数按厂商翻译：DeepSeek → `think_effort` + `reasoning_effort`；豆包 → `reasoning`；网关拒绝时去参重试。
- 系统提示词做前缀缓存：稳定前缀 + 运行时上下文（`PromptCache`），工具集合顺序固定、不随条件增删。

### 2.2 Windows 端

- `ea9cf84` 补充 GitHub 接入说明与工具清单。
- `a9acb46` 接入用户 GitHub 仓库读写与 Issue/PR。
- `8f45103` 内置 impeccable 界面打磨技能并标注引用来源。
- `d3d05da` 应用名保持 AzCode，magic/Listen 作为形态标签。
- `ab4f64b` 对齐降缓存未命中机制、插件市场与内置 ponytail。

### 2.3 Linux 端

- `25d829e` 接入用户 GitHub 仓库读写与 Issue/PR。
- `a0ca9a7` 内置 impeccable 界面打磨技能。
- `0582135` 应用名统一为 AzCode。
- `17acd87` magic GUI / Listen CLI 双形态 Linux 客户端。

### 2.4 主分支

- `5b3c762` / `1b88b7e` 文档：三端说明与 magic/Listen 命名规范。

---

## 3. GenOffice 桥接集成（v1.8.0，本次新增，暂缓）

### 3.1 目标与路线

目标：让 Android 端能产出**真格式文档**（`.docx` / `.xlsx` / `.pptx`）并在 App 内预览。

路线（已与用户确认）：**不移植 GenOffice 的 TypeScript/Electron 引擎**，而是让 Android 端作为 MCP 客户端，桥接在 PC/Termux 上运行的 `genoffice mcp --http` 服务。

- GenOffice 仓库：`genspark-ai/genoffice`（Apache-2.0），双层架构「AI 出 Markdown/HTML → 引擎映射真格式」。
- 中文 fork：`yangshun2005/HermesOffice-cn`。
- Electron / Chromium / Node / Rust 均无法直接跑在 Android 上，故只能桥接。

### 3.2 协议与数据流

- 传输：MCP Streamable HTTP / JSON-RPC 2.0。
  - `POST /mcp`：握手 `initialize`（响应头返回 `Mcp-Session-Id`）→ `notifications/initialized` → `tools/list` / `tools/call`。
  - MCP SDK `^1.30.0`，协议版本用 `2025-06-18`。
  - **重要**：服务端默认以 SSE（`text/event-stream`）返回 POST 响应，客户端必须按 SSE 逐行读 `data:` 取目标 `id`，读到流末尾会超时。
- 文件传输：`PUT /files/<name>` 上传、`GET /files/<id>/<name>` 下载、`GET /health` 健康检查。
- 生成流程：`create_docx`/`create_xlsx`/`create_pptx`（**不传 `out`**，服务端写入会话 scratch 并返回 `output_url`）→ App 下载落盘 → 调 `render`（`file` 传 `output_url`，服务端 `resolveOwnUrl` 能映射回本地路径）取逐页 PNG。
- App 内预览采用**服务端 `render` 逐页 PNG**，避免依赖任何在线 Office 查看器。

### 3.3 配置与使用步骤

1. 在电脑安装 GenOffice，运行：`genoffice mcp --http 8765`（跨设备加 `--host 0.0.0.0`，建议加 `--token <密钥>`）。
2. 手机与电脑同一局域网；若在 Termux 中跑则地址填 `127.0.0.1`。
3. App「设置 → GenOffice」开启开关，填服务地址（可带或不带 `/mcp`，会自动规范化）与可选令牌。
4. 对 Agent 说「生成一份 Word/Excel/PPT …」即可；生成后聊天中显示文档卡片 + 逐页预览，可打开或分享原始文件。

### 3.4 涉及文件（Android）

- 新增 `app/src/main/java/app/azcode/bridge/GenOfficeMcp.kt`：`GenOfficeConfig`（开关/地址/令牌）+ MCP 客户端与高层能力（`status`、`createDocument`、`renderPreview`）。
- 新增 `app/src/main/java/app/azcode/bridge/GenOfficeActivity.kt` 与 `res/layout/activity_genoffice.xml`：设置页。
- 新增 `res/layout/item_msg_document.xml`：聊天内文档卡片。
- 修改 `AgentRunner.kt`：新增 `AgentEvent.Documents`、`genoffice_status` / `genoffice_document` 两个工具（放数组末尾以稳定前缀缓存）。
- 修改 `MainActivity.kt`：处理 `Documents` 事件、`addDocument` / `openDocument` / `shareDocument`（经 FileProvider）。
- 修改 `PromptCache.kt`：补充文档生成能力说明（含未配置时的引导）。
- 修改 `res/xml/file_paths.xml`：新增 `files-path genoffice` 供 FileProvider 分享。
- 修改 `AndroidManifest.xml`：注册 `GenOfficeActivity`。
- 版本：`app/build.gradle.kts` → versionCode 45 / versionName 1.8.0。

### 3.5 尚未验证（重要）

- **端到端未联调**：无 Android 设备（`adb devices` 为空）、也无运行中的 GenOffice 服务，仅编译通过。
- MCP 握手、SSE 解析、`create_*` 与 `render` 的真实返回结构，需要在真机 + 电脑侧服务下验证。
- xlsx 的 `data` 与 pptx 的 `spec` 参数格式需按 GenOffice guide 实际约定校对。

---

## 4. 注意事项与已知坑

### 4.1 环境与构建（Android）

- JDK17：`/usr/lib/jvm/java-17-openjdk-amd64`；Android SDK：`/opt/android-sdk`（build-tools 34.0.0）；Gradle 8.9：`/opt/gradle-8.9`。**无 kotlinc**。
- 构建命令：
  ```bash
  cd /tmp/opencode/azcode-android
  JAVA_HOME=/usr/lib/jvm/java-17-openjdk-amd64 ANDROID_HOME=/opt/android-sdk \
  GRADLE_USER_HOME=/root/.gradle /opt/gradle-8.9/bin/gradle assembleDebug --no-daemon --console=plain
  ```
- 编译类命令须走受管后台终端（`background_terminal_create`），不要用自带 bash 直接跑 Gradle/Maven/Java。
- 构建告警（无害）：`MainActivity.confirmAction` redundant、`ProvidersActivity` ProgressDialog deprecated、`SettingsActivity` `versionCode` deprecated。
- APK 校验：`/opt/android-sdk/build-tools/34.0.0/aapt dump badging <apk>`，确认 `app.azcode.bridge`、版本号、`application-label:'AzCode'`。
- Android 工作树无 `gradle-wrapper.jar`，需用系统 gradle。

### 4.2 Android 编码约定

- `Switch` 一律用 `android.widget.Switch`（不要 SwitchCompat）。
- 生图参数必须按厂商翻译。
- 弹窗必须与整体设计一致，**不要用安卓底层默认弹窗**（已用自定义玻璃卡片 Dialog）。
- 用户输入/单行文本按纯文本处理，只替换公式，避免 `#` / `-` 被误判 markdown。
- LaTeX：行内 `$...$` 与块级 `$$...$$` 本地离线渲染；`normalizeLatex` 统一分隔符，`sanitizeMath` 兼容模型误写（`\\[2ex]`、`\normalsize` 等）。
- 历史压缩：全部旧历史一次性折叠为**单条**摘要，设最小增长量防抖，保护开头摘要。
- 常量：`AgentConfig.DEFAULT_MAX_STEPS=0`（无限步数）；`AgentRunner` 的 `COMPACT_THRESHOLD=40000`、`KEEP_USER_TURNS=4`、`COMPACT_MIN_GROWTH=20000`、`SUMMARY_INPUT_MAX=60000`。

### 4.3 设计令牌（Android 色值）

- 主色 `primary #3964FE`；`drawer_bg #FAFBFC`；`glass_surface #E6FFFFFF`；`surface #FFFFFF`；`background #F5F6F7`；`text_primary #0F1115`；`text_secondary #61666B`；`text_caption #ADB2B8`。

### 4.4 GenOffice 相关

- 服务端默认 SSE 响应，客户端读取方式见 3.2。
- 不带 `--token` 且非 loopback 绑定时服务端会告警「任何人可用」；生产建议加 token。
- 产物默认最大 256MB；内联资源仅在 ≤2MB 时随结果返回（否则用 `output_url` 下载）。
- 服务端 `render` / `convert-to-pdf` / `create_pdf` 会拉起隐藏 GenOffice 进程，耗时数秒。

### 4.5 其他

- GitHub Token、GenOffice 令牌等仅存应用私有存储，不读取环境变量、不硬编码。
- 提交署名统一：`Co-authored-by: monkeycode-ai <monkeycode-ai@chaitin.com>`。
- 不提交 `*.apk`；构建产物通过本地 HTTP 分发校验。
- `git push` 偶发 `gnutls_handshake()` 失败，重试可成功；GitHub API 有频率限制。

---

## 5. 后续待办（恢复开发时）

1. **GenOffice 端到端联调**：真机 + 电脑侧 `genoffice mcp --http` 服务，验证握手/SSE/生成/预览；校对 xlsx `data` 与 pptx `spec` 参数。
2. 在线预览增强：可选增量编辑工具（`docs_read` / `docs_apply`、`sheet_apply`、`slides_apply`）。
3. 停止按钮立即生效：让 `LLMTransport` 可取消。
4. 思考中卡死兜底。
5. 会话级并行：抽取 `SessionRuntime`。
6. 其他端（Windows/Linux）如需对等，再考虑各自接入 GenOffice。

---

## 6. 关键路径速查

- Android 源码：`/tmp/opencode/azcode-android/app/src/main/java/app/azcode/bridge/`
- 主循环/工具调度：`AgentRunner.kt`（工具 schema 的 `buildTools()`、工具分发 `execute()`）
- 配置：`AgentConfig.kt`（模型/思考深度/步数/提示词）、`GenOfficeMcp.kt`（GenOffice）、`GitHubClient.kt`（含 `GitHubConfig`）
- 界面：`MainActivity.kt`、`SettingsActivity.kt`、`ProvidersActivity.kt`、`SkillsActivity.kt`、`GenOfficeActivity.kt`
- LaTeX/Markdown：`Markdown.kt`、`MaxHeightScrollView.kt`
- 会话/日志：`SessionStore.kt`、`CrashLog.kt`

---

## 7. Windows 端本轮完成（2026-12-12）

分支 `260912-feat-windows-client`，按功能域分提交（每条都可单独回溯）。本轮把 Windows 端从
「单厂商 + 单会话 + 纯文本」推进到与 Android 端功能对齐的 1.0.0：

| 域 | 提交 | 主要改动 |
|----|------|----------|
| T1 扩展缝 + Win11 外观 | `da3b53c` | 工具模块反射注册（`IAgentToolModule`/`ToolRegistry`）、`ILlmClient` 抽象、`ContentPart` 多模态块、`PromptCache`/`AppConfig` partial 化、设置分节宿主、5 项侧栏导航、Mica/Acrylic 窗口材质与暗色标题栏、页面切换与消息淡入、Markdown 渲染 |
| T2 多模型接入 | `7b66c52` | OpenAI 兼容（SSE 流式 + 工具分片聚合）、Anthropic、Gemini 三类适配器与路由；多账号管理、模型拉取/测试连接、四档思考深度按厂商翻译与 400/422 去参重试 |
| T2 补丁 | `eef5aa0` | 按厂商方言翻译思考参数、流式失败回退非流式、模型拒绝多模态时去附件重试 |
| T3 会话与记忆 | `ca4e6b0` | 会话库 `%APPDATA%\AzCode\sessions`（每会话一 JSON、自动标题、旧 `conversation.json` 迁移）、侧栏会话列表、长上下文一次性折叠、四类长期记忆 CRUD 与运行时注入 |
| T3 补丁 | `7dbe0fd` | 侧栏当前项高亮、悬停重命名/删除、底部新建入口、Reload 快照去抖 |
| T4 附件与多模态 | `ee92093` | 拖放/选择/`Ctrl+V` 粘贴截图、缩略图胶囊、docx/xlsx/pptx/pdf/文本抽取、图片音频转多模态块、气泡内附件渲染 |
| T4 补丁 | `209f811` | 附件卡可点开、xlsx inlineStr 抽取修复、损坏文件与多模态降级的中文提示 |
| 运行时修复 | `132705d` | 修正 `List.Plain`（TargetType=ListBoxItem）误套 ListBox 导致的启动崩溃 |
| T5 原生能力 | `d77ccfd` | 滚轮/拖拽/启动应用/窗口枚举聚焦/剪贴板/截图/等待 9 个工具；`Ctrl+Alt+Space` 悬浮助理小窗；运行日志落盘与日志页 |
| T5 补丁 | `00f7a75` | 截图改原生 GDI（高 DPI 不裁切、支持按窗口）、热键状态在设置→日志可见 |
| T5 收敛 | `2488000` | 原生能力并入 `Services/WindowsAutomation.cs`，P/Invoke 只留一处 |
| t8 清理 | `8f9cf00` | 删除 `AttachmentStore` 中零引用的多模态降级死代码（-43 行） |
| 版本与文档 | `1d50300` / `70f4b58` | 版本号 1.0.0 并同步界面显示；重写 Windows 端能力说明 |

工具总数 25 → **34**（核心 25 + 原生桌面 9），由两个 `IAgentToolModule` 实现类反射组装，顺序固定。

### 7.1 验收（T6 质量守门）

- 构建：`dotnet build -c Release` → **0 warning 0 error**。
- 启动：主窗 `AzCode` 1180×780、`Responding=True`，七个界面面全部可用；离屏 harness 32 项断言全 PASS，14 张界面截图存 `artifacts/verify/shots/`。
- 结论：**可交付，阻塞项 0**。报告见 `artifacts/verify/report.md`（该目录被 `.gitignore` 忽略，不入库）。
- T6 报的视觉缺陷已由后续修复提交处理（不阻塞交付项已清零）：
  - `02d7a74` 修 M-1 / M-2：日志正文软换行（不再右裁）、打开或刷新即停在最新一行、页脚显示
    `路径 · 大小 · 行数`；`RuntimeLog.Tail` 改为 `ReadTail`，超过 2 MB 只读末尾 500 KB 并丢掉被截断的半行，
    页脚标注「仅显示最近 500 KB（N 行）」。
  - `4f0cce7` 修 M-3 / L-1 / L-2：附件条改等宽三列（`WrapPanel ItemWidth=88`），1/2/3/6 张都不留半行；
    引用块改左侧 3px 引导条 + 左内缩；缩略图改 `Rectangle RadiusX/Y=6` + `ImageBrush` 贴圆角。
  - `659da12` 清掉随修复悬空的 `Models/Attachment.cs` `CardSubLabel`（零引用）。
- 仍开放：**L-3** 标题栏三枚窗口按钮、附件按钮、发送按钮缺 `AutomationProperties.Name`。

### 7.2 本轮已知限制与坑

**资源键撞名会让 `DynamicResource` 取错类型（踩过两次，启动即崩）**

WPF 合并字典里后合并的同名键胜出。`Resources/Theme/Light|Dark.xaml` 的画刷与
`Resources/Controls/Basics.xaml` 的 TextBlock 样式一度同名：

- `Text.Secondary` / `Text.Caption` 既是画刷又（曾）是样式键 → `Foreground="{DynamicResource Text.Secondary}"`
  取到 `Style`，抛「System.Windows.Style 不是属性 Foreground 的有效值」，窗口首次布局即崩。
- 同一教训：`Scroll.Thumb` 同时当 `Thumb` 样式与画刷用，滚动条一出现就崩。

现状：文本样式改名 **`Text.Muted`**（13sp 次要）/ **`Text.Hint`**（12sp 说明），滚动条滑块样式改名
**`ScrollBar.Thumb`**，画刷继续用 DESIGN.md 的令牌名。**新增资源键必须避开与 `Theme/*.xaml` 同名**
（`Text.*`、`Surface.*`、`Stroke.*`、`Brand.*`、`Status.*`、`Glass.*`、`Nav.*`、`Interact.*`）。

**热键**

- 悬浮助理只绑一个组合 `Ctrl+Alt+Space`。被别的程序占用时**静默降级**（不弹错、不影响主窗），
  状态显示在「设置 → 日志」的「热键状态」。
- 本机实测该组合已被占用，稳定显示 `注册失败（可能被其它程序占用）`；用对照组合 `Ctrl+Alt+F24` 能注册成功，
  确认是占用而非代码缺陷。
- **产品建议（非缺陷）**：后续可在冲突时引导用户改键——设置里给一个可编辑热键输入 + 冲突预检，
  而不是只把状态写在日志页。

**截图 / 输入**

- 截图走原生 GDI：`PrintWindow(PW_RENDERFULLCONTENT)` 优先，失败回退 `BitBlt`。
  受保护内容、DWM 独占或最小化窗口可能只得黑图，此时返回中文 `{"ok":false,...}`，不假成功。
- `scroll` / `drag` 会移动真实光标并可能抢焦点；未参与 DWM 合成的隐藏桌面截不到真实画面（取证改用离屏渲染）。

**窗口材质**

- Mica 依赖 DWM：Win11（22H2+ 用 `SYSTEMBACKDROP_TYPE`，21H2 用 host backdrop）生效；
  Win10 回退 Acrylic，再不行退回主题纯色。离屏截图看不到 Mica，验证材质要查 DWM 属性。

**上下文 / 附件**

- 长上下文**只压一次**：`ContextCompressor` 首次折叠后，历史再长也不再折叠；要持续压缩需另行放宽阈值。
- `ContentPart.Text`（尺寸/大小摘要）目前只写不读，属「带上无害」，不是可删成员。
- `AttachmentStore.Notice` 是静态事件，`AttachmentBar` 构造时 `+=` 且未退订；单页实例下无副作用，
  将来多页面或重建 AttachmentBar 会重复提示（那时改弱引用或显式退订）。
- PDF 只抽文本层，不渲染版式；扫描件无 OCR。

**本轮未覆盖**

- 无 OCR、无语音输入/转写；文生图、Office 生成、Listen CLI 形态不做。
- 真实厂商 API 只用本地假网关验证；Anthropic / Gemini 线上密钥调用未实测，Gemini 多轮工具链未实测。

**运行要求**

- 本机只有 .NET 9 运行时，直接双击 `bin` 下的 apphost 产物会提示安装 .NET 8 Desktop Runtime；
  开发/冒烟用 SDK 自带运行时：`& "$env:USERPROFILE\.dotnet8\dotnet.exe" <dll 路径>`。
- 对外发布走自包含单文件（CTF 无关，见 README「构建」），不依赖目标机预装运行时。

### 7.3 Windows 端关键路径速查

- 外壳与导航：`MainWindow.xaml(.cs)`；窗口材质 `Services/WindowBackdrop.cs`；主题 `Services/ThemeService.cs`
- 决策循环：`Services/AgentRunner.cs`（只依赖 `ILlmClient` + `ToolRegistry`）
- 工具：`Services/ToolModule.cs`（扩展缝）、`Services/Tools/CoreTools.cs`（25）、`Services/NativeTools.cs`（9）
- 模型：`Services/LlmRouter.cs` + `Services/Llm/`（OpenAiCompat / Anthropic / Gemini / SseReader）
- 会话与记忆：`Services/SessionStore.cs`、`Services/ContextCompressor.cs`、`Services/MemoryStore.cs`
- 附件：`Services/AttachmentStore.cs`、`Services/TextExtract/DocumentText.cs`
- 桌面能力：`Services/WindowsAutomation.cs`（UIA / SendInput / 窗口 / 剪贴板 / GDI 截图 / PowerShell）
- 悬浮助理与日志：`Views/AssistWindow.xaml`、`Services/GlobalHotkey.cs`、`Services/RuntimeLog.cs`
- 界面：`Pages/ChatPage*.cs`、`Pages/MemoryPage.xaml`、`Pages/SkillsPage.xaml`、`Pages/GithubPage.xaml`、
  `Pages/LogsPage.xaml`、`Pages/Settings/*`、`Controls/*`、`Resources/Theme|Controls/*`

## 8. 后续待办（Windows 端，按优先级）

1. L-3：给标题栏三枚窗口按钮、附件、发送按钮补 `AutomationProperties.Name`（读屏与自动化定位都受益）；T6 的 M-1/M-2/M-3/L-1/L-2 已修（见 7.1）。
2. 热键冲突时引导改键（见 7.2「产品建议」）。
3. 长上下文持续压缩（当前只压一次）。
4. Anthropic / Gemini 线上密钥联调 + Gemini 多轮工具链实测。
5. Markdown 表格与任务列表、引用块引导条。
6. 自动化回归：把各域临时 harness 收敛成仓库内可跑的测试工程（当前都在 `%TEMP%`，不入库）。
