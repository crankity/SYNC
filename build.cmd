@echo off
rem Builds a single build\SYNC.exe using the C# compiler bundled with .NET Framework 4.x.
rem The SYNC Bridge Geode mod is embedded so SYNC.exe can install it on launch. Get it from
rem the "Build SYNC Bridge" GitHub Actions artifact first:
rem   gh run download -R crankity/SYNC -n sync-bridge -D build\bridge
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find csc.exe from .NET Framework 4.x
  exit /b 1
)
if not exist "%~dp0build" mkdir "%~dp0build"
set GEODE=%~dp0build\bridge\crankity.sync-bridge.geode
set RES=
if exist "%GEODE%" (
  set RES=/resource:"%GEODE%",SyncBridge.geode
) else (
  echo WARNING: %GEODE% not found; SYNC.exe will not be able to install the bridge mod.
)
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32manifest:"%~dp0src\app.manifest" /win32icon:"%~dp0assets\sync.ico" /out:"%~dp0build\SYNC.exe" ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll %RES% "%~dp0src\*.cs"
if errorlevel 1 exit /b 1
copy /y "%~dp0build\SYNC.exe" "%~dp0SYNC.exe" >nul
echo Built SYNC.exe (in the project folder and build\)
