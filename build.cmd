@echo off
rem Builds a single SYNC.exe using the C# compiler bundled with .NET Framework 4.x.
rem Every SYNC Bridge build in build\bridge (crankity.sync-bridge-<gd version>.geode) is
rem embedded, and SYNC.exe installs the one matching the player's Geometry Dash version.
rem Get them from the "Build SYNC Bridge" GitHub Actions artifacts first:
rem   gh run download -R crankity/SYNC -p "sync-bridge-*" -D build\bridge
setlocal EnableDelayedExpansion
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find csc.exe from .NET Framework 4.x
  exit /b 1
)
if not exist "%~dp0build" mkdir "%~dp0build"

set RES=
set VERSIONS=
for /r "%~dp0build\bridge" %%f in (crankity.sync-bridge-*.geode) do (
  set NAME=%%~nf
  set VER=!NAME:crankity.sync-bridge-=!
  set RES=!RES! /resource:"%%f",SyncBridge-!VER!.geode
  set VERSIONS=!VERSIONS! !VER!
)
if "!RES!"=="" (
  echo WARNING: no bridge builds in build\bridge; SYNC.exe will not be able to install the mod.
) else (
  echo Embedding SYNC Bridge for GD:!VERSIONS!
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /win32manifest:"%~dp0src\app.manifest" /win32icon:"%~dp0assets\sync.ico" /out:"%~dp0build\SYNC.exe" ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll !RES! "%~dp0src\*.cs"
if errorlevel 1 exit /b 1
copy /y "%~dp0build\SYNC.exe" "%~dp0SYNC.exe" >nul 2>nul
if errorlevel 1 (
  echo Built build\SYNC.exe. WARNING: couldn't replace SYNC.exe in the project folder; close the running SYNC and build again.
  exit /b 0
)
echo Built SYNC.exe (in the project folder and build\)
