@echo off
rem Painter IO - builds the Android APK into Build\Android\PainterIO.apk (takes a few minutes).
rem Double-click it, or run it from a terminal.
setlocal
cd /d "%~dp0"
where pwsh >nul 2>nul
if errorlevel 1 ( echo PowerShell 7 ^(pwsh^) is required to run the build scripts. & pause & exit /b 1 )
pwsh -NoProfile -File "%~dp0tools\build_apk.ps1" %*
set "CODE=%ERRORLEVEL%"
echo.
if "%CODE%"=="0" ( echo APK build finished. ) else ( echo APK build FAILED ^(exit %CODE%^). )
pause
endlocal & exit /b %CODE%
