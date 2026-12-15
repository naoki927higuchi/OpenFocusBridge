<#
.SYNOPSIS
  配布用の OpenFocusBridge-<Version>.coplugin を作る（設計.md §7「作り方」）。

.DESCRIPTION
  1. 検証済みの bin\Release-<Version>\CaptureOnePlugin\（プラグインDLL・manifest.xml・icon.png）を使う。
  2. ブリッジをフレームワーク依存・単一ファイル（win-x64、pdbなし）で発行する。
     利用者は .NET 10 Desktop Runtime（x64）を別に入れる（同梱しない）。
  3. bin\Package-<Version>\ に OpenFocusBridge-<Version>.coplugin（zip。ファイルを直下に置く）と .sha256 を作る。
     中身：manifest.xml・icon.png・OpenFocusBridgePlugin.dll・OpenFocusBridge.exe・README.md・README.ja.md・LICENSE
  - PhaseOne.Plugin.dll は入れない（Capture One が持つ。SDKの指示）。
  - 既にある同じ版の .coplugin は上書きしない（-Force で作り直す）。Distribution\ への配置はしない（公開の準備のときに行う）。

.EXAMPLE
  pwsh -File scripts\Build-Coplugin.ps1             # VERSION.txt の版
  pwsh -File scripts\Build-Coplugin.ps1 -Version 1.5.0 -Force
#>
param(
    [string]$Version,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $Version) { $Version = (Get-Content (Join-Path $root 'VERSION.txt') -Raw).Trim() }

$release = Join-Path $root "bin\Release-$Version"
$pluginDir = Join-Path $release 'CaptureOnePlugin'
foreach ($f in 'OpenFocusBridgePlugin.dll', 'manifest.xml', 'icon.png') {
    if (-not (Test-Path (Join-Path $pluginDir $f))) { throw "$pluginDir に $f がありません。先に dotnet build -c Release を実行してください。" }
}
[xml]$manifest = Get-Content (Join-Path $pluginDir 'manifest.xml') -Raw -Encoding utf8
if ($manifest.settings.version -ne $Version) { throw "manifest.xml の版数（$($manifest.settings.version)）が $Version と一致しません。" }

$pkg = Join-Path $root "bin\Package-$Version"
$coplugin = Join-Path $pkg "OpenFocusBridge-$Version.coplugin"
if ((Test-Path $coplugin) -and -not $Force) { throw "$coplugin は既にあります。作り直すときは -Force。" }

# 作業場所を作り直す（bin\Package-<版>\ はこのスクリプトだけが作る場所）
$stage = Join-Path $pkg 'stage'
$publish = Join-Path $pkg 'publish'
foreach ($d in $stage, $publish) { if (Test-Path $d) { [System.IO.Directory]::Delete($d, $true) } }
New-Item -ItemType Directory -Force $stage, $publish | Out-Null

# ブリッジ：フレームワーク依存・単一ファイル
dotnet publish (Join-Path $root 'OpenFocusBridge\OpenFocusBridge.csproj') -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $publish | Out-Host
if ($LASTEXITCODE -ne 0) { throw "dotnet publish が失敗しました（$LASTEXITCODE）。" }
$exe = Join-Path $publish 'OpenFocusBridge.exe'
$extra = @(Get-ChildItem $publish -File | Where-Object Name -ne 'OpenFocusBridge.exe')
if ($extra.Count) { throw "単一ファイルにならなかったファイルがあります：$($extra.Name -join ', ')" }
$exeVer = (Get-Item $exe).VersionInfo.ProductVersion
if (-not $exeVer.StartsWith($Version)) { throw "OpenFocusBridge.exe の版数（$exeVer）が $Version と一致しません。" }

Copy-Item (Join-Path $pluginDir 'OpenFocusBridgePlugin.dll'), (Join-Path $pluginDir 'manifest.xml'), (Join-Path $pluginDir 'icon.png') $stage
Copy-Item $exe $stage
Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'README.ja.md'), (Join-Path $root 'LICENSE') $stage

if (Test-Path $coplugin) { [System.IO.File]::Delete($coplugin) }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $coplugin, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$hash = (Get-FileHash $coplugin -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText("$coplugin.sha256", "$hash  $(Split-Path $coplugin -Leaf)`n", [System.Text.UTF8Encoding]::new($false))

# 確かめる：zipの中身が直下に並び、元のファイルと同じであること
$zip = [System.IO.Compression.ZipFile]::OpenRead($coplugin)
try {
    $names = @($zip.Entries | ForEach-Object FullName | Sort-Object)
    $expected = @(Get-ChildItem $stage -File | ForEach-Object Name | Sort-Object)
    if (Compare-Object $names $expected) { throw "zipの中身が想定と違います：$($names -join ', ')" }
} finally { $zip.Dispose() }
[System.IO.Directory]::Delete($publish, $true)

"作成した：$coplugin（$([math]::Round((Get-Item $coplugin).Length / 1KB)) KB）"
"SHA256：$hash"
"中身：$($expected -join ', ')"
