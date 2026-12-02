@echo off
rem Builds SYNC.exe using the C# compiler bundled with .NET Framework 4.x.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find csc.exe from .NET Framework 4.x
  exit /b 1
)
if not exist "%~dp0build" mkdir "%~dp0build"
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32manifest:"%~dp0src\app.manifest" /out:"%~dp0build\SYNC.exe" ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll "%~dp0src\*.cs"
if errorlevel 1 exit /b 1
echo Built build\SYNC.exe
