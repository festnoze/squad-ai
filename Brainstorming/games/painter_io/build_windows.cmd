@echo off
rem Painter IO - builds the Windows player (Build\Windows) and refreshes Build\Play (the copy tools\play.cmd launches).
rem Double-click it, or run it from a terminal. Extra arguments go to the script, for example:
rem   build_windows.cmd -NoPlayCopy     build into Build\Windows only
setlocal
cd /d "%~dp0"
where pwsh >nul 2>nul
if errorlevel 1 ( echo PowerShell 7 ^(pwsh^) is required to run the build scripts. & pause & exit /b 1 )
pwsh -NoProfile -File "%~dp0tools\build_windows.ps1" %*
set "CODE=%ERRORLEVEL%"
echo.
if "%CODE%"=="0" ( echo Windows build finished. ) else ( echo Windows build FAILED ^(exit %CODE%^). )
pause
endlocal & exit /b %CODE%
