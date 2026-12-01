<#
.SYNOPSIS
    从本地《星露谷物语》安装目录收集编译所需的引用程序集。

.DESCRIPTION
    本仓库不包含任何游戏或 SMAPI 的 DLL（版权原因）。编译前需要把它们从
    你自己已安装的游戏目录复制到 src\SmapiPatcher\refs\，打包时会嵌入 exe。

    这些 DLL 仅用于编译期嵌入，不会随源码分发。

.EXAMPLE
    .\tools\get-refs.ps1 -GameDir "D:\Steam\steamapps\common\Stardew Valley"

.EXAMPLE
    # 掌机 / GameHub 的路径
    .\tools\get-refs.ps1 -GameDir "D:\Steam\steamapps\common\Stardew Valley"
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$GameDir
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repoRoot 'src\SmapiPatcher\refs'

if (-not (Test-Path $GameDir)) {
    throw "找不到游戏目录：$GameDir"
}

$required = @(
    '0Harmony.dll',
    'CPExtBmFont.dll',
    'Lidgren.Network.dll',
    'Markdig.dll',
    'MonoGame.Framework.dll',
    'MonoMod.Common.dll',
    'Newtonsoft.Json.dll',
    'Pathoschild.Http.Client.dll',
    'Pintail.dll',
    'SMAPI.Toolkit.CoreInterfaces.dll',
    'SMAPI.Toolkit.dll',
    'SkiaSharp.dll',
    'Stardew Valley.dll',
    'StardewValley.GameData.dll',
    'Steamworks.NET.dll',
    'System.Net.Http.Formatting.dll',
    'TMXTile.dll',
    'TextCopy.dll',
    'VdfConverter.dll',
    'xTile.dll'
)

# 游戏根目录 + Mods 子目录（部分 dll 由 mod 提供，如 CPExtBmFont.dll）
$searchRoots = @($GameDir)
$modsDir = Join-Path $GameDir 'Mods'
if (Test-Path $modsDir) { $searchRoots += $modsDir }

New-Item -ItemType Directory -Path $target -Force | Out-Null

$found = 0
$missing = @()

foreach ($name in $required) {
    $hit = $null
    foreach ($root in $searchRoots) {
        $hit = Get-ChildItem -Path $root -Filter $name -Recurse -File -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($hit) { break }
    }

    if ($hit) {
        Copy-Item $hit.FullName -Destination (Join-Path $target $name) -Force
        Write-Host ("  [OK]   {0}  <- {1}" -f $name, $hit.DirectoryName)
        $found++
    }
    else {
        Write-Host ("  [MISS] {0}" -f $name) -ForegroundColor Yellow
        $missing += $name
    }
}

Write-Host ""
Write-Host ("完成：{0}/{1} 个引用程序集已就位 -> {2}" -f $found, $required.Count, $target)

if ($missing.Count -gt 0) {
    Write-Host ""
    Write-Host "缺失的文件（通常是没装对应 mod，或用的是精简版游戏）：" -ForegroundColor Yellow
    $missing | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
    Write-Host "缺少时程序仍可编译，但运行时解析这些类型会失败。" -ForegroundColor Yellow
    exit 1
}
