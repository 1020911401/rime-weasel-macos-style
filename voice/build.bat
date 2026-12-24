@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set SPEECH=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll
if not exist "%CSC%" (
  echo csc.exe not found: %CSC%
  exit /b 1
)
if not exist "%SPEECH%" (
  echo System.Speech.dll not found: %SPEECH%
  exit /b 1
)
cd /d "%~dp0"
"%CSC%" /nologo /target:winexe /platform:x64 /out:ImeVoice.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%SPEECH%" VoiceInput.cs
if errorlevel 1 exit /b 1
echo Built ImeVoice.exe
