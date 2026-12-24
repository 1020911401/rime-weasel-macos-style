$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /out:"$src\ImeEnglishSuggest.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$src\EnglishSuggest.cs"
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

$dest = Join-Path $env:LOCALAPPDATA 'Programs\RimeEnglishSuggest'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Get-Process ImeEnglishSuggest -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300
Copy-Item "$src\ImeEnglishSuggest.exe" "$dest\ImeEnglishSuggest.exe" -Force
Copy-Item "$src\EnglishSuggest.cs" "$dest\EnglishSuggest.cs" -Force
Copy-Item "$src\english_words.txt" "$dest\english_words.txt" -Force

$cfg = Join-Path $env:APPDATA 'RimeImeHud'
New-Item -ItemType Directory -Force -Path $cfg | Out-Null
$w = Join-Path $cfg 'english_words.txt'
if (-not (Test-Path $w)) { Copy-Item "$src\english_words.txt" $w }
$ex = Join-Path $cfg 'english_exclude.txt'
if (-not (Test-Path $ex)) {
@"
windowsterminal
wt
cmd
conhost
powershell
pwsh
mintty
bash
code
code-insiders
cursor
devenv
idea64
pycharm64
webstorm64
clion64
goland64
rider64
sublime_text
notepad++
imehud
imevoice
englishsuggest
"@ | Set-Content -Path $ex -Encoding UTF8
}
Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'RimeEnglishSuggest' -Value "`"$dest\ImeEnglishSuggest.exe`""
Start-Process "$dest\ImeEnglishSuggest.exe"
Write-Output "Installed: $dest\ImeEnglishSuggest.exe"
