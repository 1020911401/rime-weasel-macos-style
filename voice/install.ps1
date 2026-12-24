$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$speech = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
if (-not (Test-Path $speech)) { throw "System.Speech.dll not found: $speech" }

& $csc /nologo /target:winexe /platform:x64 /out:"$src\ImeVoice.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$speech" "$src\VoiceInput.cs"
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

$dest = Join-Path $env:LOCALAPPDATA 'Programs\RimeVoiceInput'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item "$src\ImeVoice.exe" "$dest\ImeVoice.exe" -Force
Copy-Item "$src\VoiceInput.cs" "$dest\VoiceInput.cs" -Force

Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'RimeVoiceInput' -Value "`"$dest\ImeVoice.exe`""
Get-Process ImeVoice -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process "$dest\ImeVoice.exe"
Write-Output "Installed: $dest\ImeVoice.exe (Ctrl+Alt+V 开始/结束听写，autostart RimeVoiceInput)"
