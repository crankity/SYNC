@echo off
rem Builds SYNC.exe and the test runner, then runs the tests.
setlocal
call "%~dp0..\build.cmd" || exit /b 1
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:exe /out:"%~dp0..\build\SyncTests.exe" /r:"%~dp0..\build\SYNC.exe" ^
  /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "%~dp0SyncTests.cs" || exit /b 1
"%~dp0..\build\SyncTests.exe"
