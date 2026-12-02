@echo off
rem Builds the SYNC folder: SYNC.exe + GeodePluginInstall.exe (with the bridge .geode embedded).
rem The .geode comes from the "Build SYNC Bridge" GitHub Actions artifact; pass its path
rem or put it at build\bridge\crankity.sync-bridge.geode.
setlocal
set ROOT=%~dp0
set GEODE=%~1
if "%GEODE%"=="" set GEODE=%ROOT%build\bridge\crankity.sync-bridge.geode
if not exist "%GEODE%" (
  echo Missing %GEODE%
  echo Download the sync-bridge artifact from GitHub Actions first:
  echo   gh run download -R crankity/SYNC -n sync-bridge -D build\bridge
  exit /b 1
)
call "%ROOT%build.cmd" || exit /b 1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /win32manifest:"%ROOT%src\app.manifest" ^
  /out:"%ROOT%build\GeodePluginInstall.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  /resource:"%GEODE%",SyncBridge.geode "%ROOT%installer\GeodePluginInstall.cs" || exit /b 1
if not exist "%ROOT%dist\SYNC" mkdir "%ROOT%dist\SYNC"
copy /y "%ROOT%build\SYNC.exe" "%ROOT%dist\SYNC\SYNC.exe" >nul
copy /y "%ROOT%build\GeodePluginInstall.exe" "%ROOT%dist\SYNC\GeodePluginInstall.exe" >nul
echo Built dist\SYNC\SYNC.exe and dist\SYNC\GeodePluginInstall.exe
