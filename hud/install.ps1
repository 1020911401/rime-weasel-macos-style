$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }

& $csc /nologo /target:winexe /out:"$src\ImeHud.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$src\ImeHud.cs" "$src\HelpOverlay.cs"
if ($LASTEXITCODE -ne 0) { throw "build failed" }

Get-Process ImeHud -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
$dest = Join-Path $env:LOCALAPPDATA 'Programs\RimeImeHud'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item "$src\ImeHud.exe" "$dest\ImeHud.exe" -Force
Copy-Item "$src\ImeHud.cs" "$dest\ImeHud.cs" -Force
Copy-Item "$src\HelpOverlay.cs" "$dest\HelpOverlay.cs" -Force

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $runKey -Name 'RimeImeHud' -Value "`"$dest\ImeHud.exe`""

Start-Process "$dest\ImeHud.exe"
Write-Output "Installed: $dest\ImeHud.exe (autostart RimeImeHud)"
