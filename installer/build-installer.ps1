<#
.SYNOPSIS
  一键打 AzCode Windows 安装包（MSI）+ 便携 zip + SHA256 校验文件。

.DESCRIPTION
  流程：dotnet publish（win-x64 自包含单文件）→ 清掉 pdb → wix build 出 MSI
        → 便携 zip → SHA256SUMS.txt（sha256sum 格式，可直接 `sha256sum -c`）。

  产物都落在仓库根的 dist/（已在 .gitignore 中，不进仓库）：
    dist/app/AzCode.Desktop.exe
    dist/AzCode-<版本>-win-x64.msi
    dist/AzCode-<版本>-win-x64.zip
    dist/SHA256SUMS.txt

  除 NuGet 还原外不依赖网络。WiX 需要预先安装：
    dotnet tool install --global wix
    wix extension add --global WixToolset.UI.wixext/5.0.2

.PARAMETER Version
  产品版本，默认从 src/AzCode.Desktop/AzCode.Desktop.csproj 的 <Version> 读取。

.PARAMETER SkipPublish
  复用已有的 dist/app（调试打包时省时间）。

.EXAMPLE
  pwsh installer/build-installer.ps1
#>
[CmdletBinding()]
param(
    [string]$Version,
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$repo = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $repo 'src/AzCode.Desktop/AzCode.Desktop.csproj'
$dist = Join-Path $repo 'dist'
$appDir = Join-Path $dist 'app'
$wxs = Join-Path $PSScriptRoot 'AzCode.wxs'

# 优先用仓库约定的 SDK 位置（本机只有 ~/.dotnet8 带 SDK）
$dotnet = Join-Path $env:USERPROFILE '.dotnet8\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }

$wix = Join-Path $env:USERPROFILE '.dotnet\tools\wix.exe'
if (-not (Test-Path $wix)) { $wix = 'wix' }

if (-not $Version) {
    $m = Select-String -Path $proj -Pattern '<Version>([^<]+)</Version>'
    if (-not $m) { throw "无法从 $proj 读取 <Version>" }
    $Version = $m.Matches[0].Groups[1].Value.Trim()
}

$msi = Join-Path $dist "AzCode-$Version-win-x64.msi"
$zip = Join-Path $dist "AzCode-$Version-win-x64.zip"
$sums = Join-Path $dist 'SHA256SUMS.txt'

Write-Host "== AzCode $Version installer build ==" -ForegroundColor Cyan
Write-Host "repo   : $repo"
Write-Host "dotnet : $dotnet"
Write-Host "wix    : $wix"

New-Item -ItemType Directory -Force -Path $dist | Out-Null

if (-not $SkipPublish) {
    Write-Host "`n[1/4] publish (win-x64, self-contained, single file)" -ForegroundColor Cyan
    if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
    & $dotnet publish $proj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $appDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败（exit $LASTEXITCODE）" }
}
else {
    Write-Host "`n[1/4] publish 跳过（-SkipPublish）"
    if (-not (Test-Path (Join-Path $appDir 'AzCode.Desktop.exe'))) {
        throw "dist/app 里没有 AzCode.Desktop.exe，去掉 -SkipPublish 重跑"
    }
}

# 单文件产物不需要 pdb；顺带让 <Files Include="..\dist\app\**"> 只收 exe（CI 用 -SkipPublish 时也要清）
Get-ChildItem $appDir -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

Write-Host "`n[2/4] wix build -> MSI" -ForegroundColor Cyan
if (Test-Path $msi) { Remove-Item $msi -Force }
& $wix build $wxs -arch x64 -o $msi -ext WixToolset.UI.wixext
if ($LASTEXITCODE -ne 0) { throw "wix build 失败（exit $LASTEXITCODE）" }
if (-not (Test-Path $msi)) { throw "wix build 未产出 $msi" }

Write-Host "`n[3/4] 便携 zip" -ForegroundColor Cyan
if (Test-Path $zip) { Remove-Item $zip -Force }
# 压 app 目录里的内容，解压后直接就是 AzCode.Desktop.exe
$staging = Join-Path $dist '_zipstage'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Force -Path $staging | Out-Null
Copy-Item (Join-Path $appDir '*') $staging -Recurse -Force
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $staging -Recurse -Force

Write-Host "`n[4/4] SHA256SUMS.txt" -ForegroundColor Cyan
$lines = @()
foreach ($f in @($msi, $zip)) {
    $h = (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines += "$h  $(Split-Path $f -Leaf)"
}
# 标准 sha256sum 格式：<hash><两个空格><文件名>，LF 换行
[System.IO.File]::WriteAllText($sums, ($lines -join "`n") + "`n", [System.Text.UTF8Encoding]::new($false))

Write-Host "`n== 完成 ==" -ForegroundColor Green
foreach ($f in @($msi, $zip, $sums)) {
    $item = Get-Item $f
    "{0,-40} {1,8:N2} MB" -f $item.Name, ($item.Length / 1MB)
}
Write-Host "`n校验：Get-FileHash dist/AzCode-$Version-win-x64.msi -Algorithm SHA256"
