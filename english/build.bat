@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
cd /d "%~dp0"
"%CSC%" /nologo /target:winexe /out:ImeEnglishSuggest.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll EnglishSuggest.cs
if errorlevel 1 exit /b 1
echo Built ImeEnglishSuggest.exe
