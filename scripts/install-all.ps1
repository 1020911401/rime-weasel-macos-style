# 一键在新电脑上安装这套小狼毫定制（Rime 配置 + HUD + 语音 + 英文补全）
#
# 前提（只装一次）：这台电脑已有 小狼毫 Weasel 0.18 + 雾凇拼音 rime-ice 并且能正常打字
#   - Weasel 安装包：https://github.com/rime/weasel/releases (0.18.0)
#   - 雾凇拼音：https://github.com/iDvel/rime-ice/releases（把 cn_dicts/、rime_ice.* 等拷进 %APPDATA%\Rime，部署一次）
#
# 用法（在仓库根目录开 PowerShell）：
#   powershell -ExecutionPolicy Bypass -File .\scripts\install-all.ps1
# 可选参数：
#   -SkipPredictDb      不自动下载 predict.db（联想词库）
#   -SkipWeaselRestart  不重启 WeaselServer / 不部署
#
# 说明：脚本只覆盖本仓库里的几个文件（default.custom.yaml / rime_ice.custom.yaml /
# weasel.custom.yaml / lua/ / icons/），其它已有定制不动；会先把原 %APPDATA%\Rime 备份一份。

param(
  [switch]$SkipPredictDb,
  [switch]$SkipWeaselRestart
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$rimeDir = Join-Path $env:APPDATA 'Rime'

Write-Output '== 1/6 检查环境'
$weasel = $null
foreach ($p in @(
    'C:\Program Files\Rime\weasel-0.18.0\WeaselDeployer.exe',
    'C:\Program Files (x86)\Rime\weasel-0.18.0\WeaselDeployer.exe'
)) { if (Test-Path $p) { $weasel = $p; break } }
if (-not $weasel) {
    $hit = Get-ChildItem 'C:\Program Files','C:\Program Files (x86)' -Filter 'weasel-*\WeaselDeployer.exe' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($hit) { $weasel = $hit.FullName }
}
if (-not $weasel) { throw '没找到 WeaselDeployer.exe：请先安装小狼毫 Weasel 0.18（https://github.com/rime/weasel/releases）' }
$weaselDir = Split-Path -Parent $weasel
Write-Output "   Weasel: $weaselDir"

if (-not (Test-Path (Join-Path $rimeDir 'rime_ice.schema.yaml'))) {
    throw "没找到 $rimeDir\rime_ice.schema.yaml：请先安装并部署雾凇拼音 rime-ice（https://github.com/iDvel/rime-ice/releases）"
}
Write-Output '   rime-ice 已就绪'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "缺少 .NET Framework 4.x 的 csc.exe：$csc" }

Write-Output '== 2/6 备份并复制 Rime 配置'
if (Test-Path $rimeDir) {
    $bak = "$rimeDir.bak.$(Get-Date -Format 'yyyyMMdd_HHmmss')"
    Copy-Item $rimeDir $bak -Recurse -Force
    Write-Output "   已备份到 $bak"
} else {
    New-Item -ItemType Directory -Force -Path $rimeDir | Out-Null
}
$cfg = Join-Path $repo 'rime-config'
foreach ($f in @('default.custom.yaml','rime_ice.custom.yaml','weasel.custom.yaml')) {
    Copy-Item (Join-Path $cfg $f) (Join-Path $rimeDir $f) -Force
}
New-Item -ItemType Directory -Force -Path (Join-Path $rimeDir 'lua') | Out-Null
Copy-Item (Join-Path $cfg 'lua\*') (Join-Path $rimeDir 'lua') -Force
New-Item -ItemType Directory -Force -Path (Join-Path $rimeDir 'icons') | Out-Null
Copy-Item (Join-Path $cfg 'icons\*') (Join-Path $rimeDir 'icons') -Force
Write-Output '   custom yaml / lua / icons 已复制'

Write-Output '== 3/6 联想词库 predict.db'
$predict = Join-Path $rimeDir 'predict.db'
if ((Test-Path $predict) -and ((Get-Item $predict).Length -gt 100000)) {
    Write-Output '   已存在，跳过'
} elseif ($SkipPredictDb) {
    Write-Output '   已指定 -SkipPredictDb，跳过（只是没有中文联想候选）'
} else {
    $url = 'https://github.com/rime/librime-predict/releases/download/data-1.0/predict.db'
    Write-Output "   下载 $url"
    Invoke-WebRequest -Uri $url -OutFile $predict -UseBasicParsing
    Write-Output ("   predict.db 大小 {0:N0} 字节" -f (Get-Item $predict).Length)
}
if (-not (Test-Path (Join-Path $rimeDir 'wanxiang-lts-zh-hans.gram'))) {
    Write-Output '   提示：没有万象语法模型 wanxiang-lts-zh-hans.gram（可选，只影响整句打分；要的话按 README 放进 Rime 目录）'
}

if (-not $SkipWeaselRestart) {
    Write-Output '== 4/6 部署并重启小狼毫'
    & $weasel /deploy | Out-Null
    Get-Process WeaselServer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    Start-Process (Join-Path $weaselDir 'WeaselServer.exe')
    Start-Sleep -Milliseconds 1500
    Write-Output '   已部署并重启 WeaselServer'
} else {
    Write-Output '== 4/6 跳过部署（-SkipWeaselRestart）'
}

Write-Output '== 5/6 HUD / 语音 / 英文补全'
foreach ($s in @('hud\install.ps1','voice\install.ps1','english\install.ps1')) {
    $p = Join-Path $repo $s
    if (Test-Path $p) {
        Write-Output "   -> $s"
        & powershell -NoProfile -ExecutionPolicy Bypass -File $p
    }
}

Write-Output '== 6/6 完成'
Write-Output '   - Ctrl+空格 切中/英；Ctrl+Alt+H 看操作说明；Ctrl+Alt+V 语音听写'
Write-Output '   - 语音需要系统装有中文离线识别器（SAPI MS-2052-80-DESK）且有可用的麦克风'
Write-Output '   - 如果 Ctrl+空格 会切到微软拼音：按 README 用 scripts\remove_ms_pinyin.ps1 移除它'
