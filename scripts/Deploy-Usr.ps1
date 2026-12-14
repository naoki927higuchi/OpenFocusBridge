<#
.SYNOPSIS
  検証済みの bin\Release-<Version>\ を C:\usr\OpenFocusBridge\ へ配置し、Capture One のプラグインとして登録する。

.DESCRIPTION
  - 配置先：C:\usr\OpenFocusBridge\（ブリッジEXE一式）と C:\usr\OpenFocusBridge\CaptureOnePlugin\（プラグイン）。
  - 登録：%LOCALAPPDATA%\CaptureOne\Plugins\<id>（manifest.xml の id）を C:\usr\OpenFocusBridge\CaptureOnePlugin への
    ジャンクションにする（Capture One は自分のプラグインフォルダーしか見ないため）。1.4.0までの id（local.openfocusbridge）の
    ジャンクションが残っていれば外す。
  - Capture One の起動中はプラグインのDLLがプラグインホストに読み込まれているため配置しない。ブリッジの起動中も配置しない。
  - 古い配置はごみ箱へ移す。pdbは写さない。写した全ファイルのSHA256を元と照合する。
  - ユーザーデータは %LOCALAPPDATA%\OpenFocusBridge\ にあり、配置先には置かれない。

.EXAMPLE
  pwsh -File scripts\Deploy-Usr.ps1            # VERSION.txt の版を配置
  pwsh -File scripts\Deploy-Usr.ps1 -Version 1.2.0
  pwsh -File scripts\Deploy-Usr.ps1 -Unregister # プラグインの登録（ジャンクション）だけを外す
  pwsh -File scripts\Deploy-Usr.ps1 -BridgeOnly # ブリッジEXEだけを更新（Capture One の起動中でもよい。プラグインDLLは触らない）
#>
param(
    [string]$Version,
    [string]$Target = 'C:\usr\OpenFocusBridge',
    [switch]$Unregister,
    [switch]$BridgeOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$pluginId = 'naoki927higuchi.openfocusbridge'   # OpenFocusBridgePlugin\manifest.xml の id と同じ
$oldPluginIds = @('local.openfocusbridge')     # 1.4.0までの id
$link = Join-Path $env:LOCALAPPDATA "CaptureOne\Plugins\$pluginId"

function Remove-Link([string]$link = $script:link) {
    if (Test-Path $link) {
        $item = Get-Item $link -Force
        if (-not $item.LinkType) { throw "$link はジャンクションではありません。手動で確認してください。" }
        # ジャンクション自体だけを消す（リンク先の中身は消さない）
        [System.IO.Directory]::Delete($link)
        "登録を外した：$link"
    }
}

if (-not $BridgeOnly -and (Get-Process CaptureOne -ErrorAction SilentlyContinue)) { throw 'Capture One が起動中です。終了してから実行してください（プラグインのDLLがプラグインホストに読み込まれて使用中のため）。ブリッジだけなら -BridgeOnly。' }
if (Get-Process OpenFocusBridge -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Target\*" }) { throw "配置先の OpenFocusBridge が起動中です。終了してから実行してください。" }

function Remove-OldLinks {
    foreach ($old in $oldPluginIds) { Remove-Link (Join-Path $env:LOCALAPPDATA "CaptureOne\Plugins\$old") }
}

if ($Unregister) { Remove-Link; Remove-OldLinks; return }

if (-not $Version) { $Version = (Get-Content (Join-Path $root 'VERSION.txt') -Raw).Trim() }
$src = Join-Path $root "bin\Release-$Version"
if (-not (Test-Path (Join-Path $src 'OpenFocusBridge.exe'))) { throw "$src にビルド成果物がありません。" }

if ($BridgeOnly) {
    # プラグイン（CaptureOnePlugin\）以外を上書きする。プラグインDLLは使用中でも関係ない。
    $files = Get-ChildItem $src -File | Where-Object { $_.Extension -ne '.pdb' }
    foreach ($f in $files) { Copy-Item $f.FullName (Join-Path $Target $f.Name) -Force }
    $bad = @($files | Where-Object { (Get-FileHash $_.FullName).Hash -ne (Get-FileHash (Join-Path $Target $_.Name)).Hash })
    if ($bad.Count) { throw "SHA256が一致しないファイルがあります：$($bad.Name -join ', ')" }
    "ブリッジだけを更新した：$Version → $Target（$($files.Count)ファイル、SHA256一致。プラグインは更新していない）"
    return
}
if (-not (Test-Path (Join-Path $src 'CaptureOnePlugin\OpenFocusBridgePlugin.dll'))) { throw "$src\CaptureOnePlugin にプラグインがありません。" }

# 古い配置をごみ箱へ（空のフォルダーはそのまま使う）
if ((Test-Path $Target) -and (Get-ChildItem $Target -Force | Select-Object -First 1)) {
    Add-Type -AssemblyName Microsoft.VisualBasic
    [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($Target, 'OnlyErrorDialogs', 'SendToRecycleBin')
    "古い配置をごみ箱へ移した：$Target"
}
New-Item -ItemType Directory -Force $Target | Out-Null

$files = Get-ChildItem $src -Recurse -File | Where-Object { $_.Extension -ne '.pdb' }
foreach ($f in $files) {
    $rel = $f.FullName.Substring($src.Length + 1)
    $dst = Join-Path $Target $rel
    New-Item -ItemType Directory -Force (Split-Path $dst -Parent) | Out-Null
    Copy-Item $f.FullName $dst
}
$bad = @($files | Where-Object {
    $rel = $_.FullName.Substring($src.Length + 1)
    (Get-FileHash $_.FullName).Hash -ne (Get-FileHash (Join-Path $Target $rel)).Hash
})
if ($bad.Count) { throw "SHA256が一致しないファイルがあります：$($bad.Name -join ', ')" }
"配置した：$Version → $Target（$($files.Count)ファイル、SHA256一致）"

# プラグインの登録（ジャンクション）
New-Item -ItemType Directory -Force (Split-Path $link -Parent) | Out-Null
Remove-OldLinks
Remove-Link
New-Item -ItemType Junction -Path $link -Target (Join-Path $Target 'CaptureOnePlugin') | Out-Null
"登録した：$link → $(Join-Path $Target 'CaptureOnePlugin')"
