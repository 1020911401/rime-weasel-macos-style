@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo csc.exe not found: %CSC%
  exit /b 1
)
cd /d "%~dp0"
"%CSC%" /nologo /target:winexe /out:ImeHud.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll ImeHud.cs HelpOverlay.cs
if errorlevel 1 exit /b 1
echo Built ImeHud.exe
