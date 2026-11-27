@echo off
rem Rebuild GlassReader.exe from src\*.cs using the C# compiler that ships with Windows.
rem No Visual Studio or SDK needed. Just double-click this file.
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo [ERROR] .NET Framework 4 compiler ^(csc.exe^) not found.
  pause
  exit /b 1
)
"%FW%\csc.exe" /nologo /noconfig /codepage:65001 /target:winexe /optimize+ /platform:anycpu ^
  /win32icon:src\app.ico /out:GlassReader.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll ^
  /r:"%FW%\WPF\WindowsBase.dll" /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\PresentationFramework.dll" ^
  src\*.cs
if errorlevel 1 (
  echo.
  echo [FAILED] See the errors above.
  if not defined CI pause
  exit /b 1
)
echo [OK] Built GlassReader.exe
if not defined CI pause
