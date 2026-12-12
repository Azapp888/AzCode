# AzCode Windows 安装包（WiX v5）

用 WiX Toolset v5 把自包含发布产物打成 per-user MSI，同时产出便携 zip 与 SHA256 校验文件。

## 一次构建

```powershell
# 在仓库根执行（需要 .NET 8 SDK + WiX 5）
pwsh installer/build-installer.ps1
```

产物（仓库根 `dist/`，已被 `.gitignore` 忽略）：

| 文件 | 说明 |
| --- | --- |
| `dist/app/AzCode.Desktop.exe` | 自包含单文件（win-x64，不依赖目标机 .NET 运行时） |
| `dist/AzCode-1.0.0-win-x64.msi` | 安装包（约 53 MB，Cab 内嵌 + 高压缩） |
| `dist/AzCode-1.0.0-win-x64.zip` | 便携版（解压即用，zip 根就是 exe） |
| `dist/SHA256SUMS.txt` | 标准 `sha256sum` 格式，可 `sha256sum -c` 校验 |

常用参数：`-Version 1.0.1` 指定版本（默认读 csproj 的 `<Version>`）；`-SkipPublish` 复用已有 `dist/app`。

## 安装包做了什么

- **per-user 安装**：`Scope="perUser"`，默认装到 `%LOCALAPPDATA%\Programs\AzCode`，不需要管理员提权，
  不弹 UAC。
- **可改安装目录**：命令行可覆盖

  ```powershell
  msiexec /i dist\AzCode-1.0.0-win-x64.msi /qn INSTALLDIR="D:\Apps\AzCode"
  ```

- **开始菜单快捷方式**：`%APPDATA%\Microsoft\Windows\Start Menu\Programs\AzCode\AzCode.lnk`（带应用图标）。
- **ARP 卸载项**：显示名 `AzCode`、版本 1.0.0、发布者 `Azapp`、帮助链接指向仓库；`ModifyPath`/`UninstallString`
  为 `MsiExec.exe /X{ProductCode}`。
- **安装向导**：`WixUI_InstallDir` 标准向导（欢迎 → 许可 → 安装目录 → 安装 → 完成），
  许可页内嵌仓库 `LICENSE`（`installer/License.rtf`，由 MIT 原文转 RTF）。
- **卸载行为**：只删程序目录与开始菜单快捷方式，**不动 `%APPDATA%\AzCode`**（配置、会话、技能、记忆、日志都在那里）。

## 静默安装 / 卸载（冒烟用）

```powershell
msiexec /i dist\AzCode-1.0.0-win-x64.msi /qn INSTALLDIR="$env:TEMP\azcode-install-test"
# 启动 $env:TEMP\azcode-install-test\AzCode.Desktop.exe，确认窗口标题 AzCode
msiexec /x dist\AzCode-1.0.0-win-x64.msi /qn
```

## 文件

| 文件 | 作用 |
| --- | --- |
| `AzCode.wxs` | WiX v5 源文件（Package/Feature/Component/Files/UI，全部按仓库根相对路径解析） |
| `build-installer.ps1` | 一键脚本：publish → 清 pdb → wix build → zip → SHA256SUMS |
| `License.rtf` | 许可页正文（仓库 LICENSE 的 RTF 版） |

## 注意

- `<Files Include="..\dist\app\**">` 的路径**相对 .wxs 文件**；`<Icon SourceFile>` 与
  `WixUILicenseRtf` 则**相对当前工作目录**（仓库根）。改路径时别搞混，否则报 WIX0103 / WIX8601。
- `Files` 只支持 `Include`，没有 `Exclude`：所以脚本发布后主动删 `.pdb`，让 `**` 只收 exe。
- 产品代码（ProductCode）每次构建都会变（WiX 默认），升级时用 `MajorUpgrade` + 固定 `UpgradeCode`；
  卸载请用「应用和功能」或 `msiexec /x <msi>`，不要拿旧 ProductCode 去卸新包。
- `ARPNOMODIFY` 由 `WixUI_InstallDir` 自带，业务侧再声明会触发 WIX0091 重复属性。
- 中文字符串需要 `Package/@Codepage="65001"`，否则报 WIX0311（代码页 1252 装不下中文）。
- `build-installer.ps1` 含中文消息，**必须保存为 UTF-8 with BOM**：Windows PowerShell 5.1 会把无 BOM 的
  UTF-8 当 ANSI 读，中文变乱码并直接解析失败（`Missing closing '}'`）。PowerShell 7 / CI 无此问题。
  改完脚本记得确认前三字节是 `EF BB BF`。

## 发布口径

**官方 Release 资产以手工 `dist/` 产物为准**：先本地 `pwsh installer/build-installer.ps1`，用
`SHA256SUMS.txt` 复算核对，再上传。CI 只在该 tag **还没有 Release** 时兜底创建，且兜底资产名带 `-ci`
后缀、附带 `SHA256SUMS-ci.txt`；**重复推 tag 不会篡改已发布的官方资产**（release job 第一步
`gh release view` 命中即整段跳过，日志打印「Release 已存在，保留官方资产，跳过 CI 兜底上传」）。

人工发版：

```powershell
pwsh installer/build-installer.ps1
Get-Content dist\SHA256SUMS.txt                     # 记录两行哈希
Get-FileHash dist\AzCode-1.0.0-win-x64.msi, dist\AzCode-1.0.0-win-x64.zip -Algorithm SHA256   # 复算核对
# 上传 MSI + zip + SHA256SUMS.txt 三个文件到 Release
```

为什么不能让 CI 构建后覆盖：MSI 内嵌 ProductCode 与时间戳、zip 是重新压缩的，**每次构建哈希都变**。
覆盖已发布资产会让用户手里的 `SHA256SUMS.txt` 全部失效。实测差异：CI 版 msi 55037952 / zip 70218436，
官方 dist 是 55033856 / 68036759。

### AtomGit 发版踩坑（实测，官方 v5 API）

1. Release 对象**不暴露数字 id**，全程用 tag 标识。上传流程：
   `GET /api/v5/repos/{owner}/{repo}/releases/{tag}/upload_url?file_name=NAME` → 返回 `{url, headers}`
   → 原样带这些 headers `PUT` 到 OSS，`x-obs-callback` 回调自动登记为资产，**没有"确认上传"接口**。
2. `PUT` 的 `Content-Type` 必须等于预签名返回值（`msi=application/x-msdownload`、`zip=application/zip`）；
   自己填 `application/octet-stream` 会 **401**（小文本文件只因恰好匹配才侥幸通过）。
3. `PATCH` 正文时 `Content-Type` 必须字面 `application/json; charset=UTF-8`；.NET `StringContent`
   默认发小写 `charset=utf-8` → **400 Request body parsing error**。
4. 读回别用 `Invoke-RestMethod`（响应头没有 charset 时会按 latin1 解码，看着像乱码、但存储是好的）：
   用 `HttpClient` 取字节 + `UTF8.GetString`。
5. PS 5.1 的 `.ps1` 含中文且无 BOM 会按 ANSI 解析失败——与 `build-installer.ps1` 同一个坑，
   脚本要么纯 ASCII，要么存 **UTF-8 with BOM**。
6. AtomGit 发行版页面会自动挂 4 个 source 归档（`.zip` / `.tar.gz` / `.tar.bz2` / `.tar`），
   那是平台行为，不是我们上传的资产。

### GitHub 发版踩坑（实测）

1. PS 5.1 的 `Invoke-RestMethod` 对 **422** 会吞掉错误体、`-Body <bytes>` 不可靠 → 用 .NET `HttpClient`。
2. **推 tag 会触发 CI 的 release job**（这是历史坑）：早期版本会新建同名 Release 并上传 CI 重建产物，
   把官方资产顶掉。现在 release job 先查 `gh release view <tag>`，已存在就跳过，见上「发布口径」。

## CI

`.github/workflows/windows.yml` 在 `windows-latest` 上装 WiX（`dotnet tool install --global wix` +
`wix extension add WixToolset.UI.wixext`），调用同一个脚本产出三件套并作为 workflow artifact 上传
（任何分支 push 都跑，方便日常验证）。

tag 触发的 `release` job 分两条路径：

| 情况 | 行为 |
| --- | --- |
| 该 tag 已有 Release | 只打印「Release 已存在，保留官方资产，跳过 CI 兜底上传」，**不下载、不改名、不创建、不上传** |
| 该 tag 没有 Release | 下载 artifact → 资产改名 `*-ci.msi` / `*-ci.zip` → 生成 `SHA256SUMS-ci.txt` → 创建 Release 并上传三件（带 `-ci` 后缀，不与官方同名） |
