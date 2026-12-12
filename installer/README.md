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

## CI

`.github/workflows/windows.yml` 在 `windows-latest` 上装 WiX（`dotnet tool install --global wix` +
`wix extension add WixToolset.UI.wixext`），调用同一个脚本产出三件套并上传；
打 `windows-v*` tag 时把 MSI + zip + `SHA256SUMS.txt` 挂到 Release。
